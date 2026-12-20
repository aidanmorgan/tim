using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-WAY-INSTALL: physics commits alone. Installs never wait for, and are never faulted by, a presentation
/// consumer (contract spec-engine-one-way-install.md, rows OW-1, OW-2, OW-4 and OW-8).</summary>
public sealed class OneWayInstallTests
{
    /// <summary>OW-1. The Animation consumer is withheld: every control and read addressed to it is buffered by the harness and never
    /// delivered. Defect excluded: a renderer that never answers stops Run, Step, Reset or completion (before this story each install
    /// waited 250 ms for receipts and then failed). Identities and ticks are exact by contract: the projection is the per-install epoch
    /// and strictly increases with every committed install; the world generation advances only on Configure and Reset.</summary>
    [Fact]
    public async Task InstallsCommitWithTheAnimationConsumerWithheld()
    {
        var withheldControls = new List<byte[]>();
        var withheldReads = new List<WorkshopPhysicalPublication>();
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings, h =>
        {
            h.ScheduleControl = (bytes, recipient) => { if (recipient == WorkshopRuntimeRole.Animation) withheldControls.Add(bytes); };
            h.AnimationReadDelivery = withheldReads.Add;
        });
        var projection = harness.Schedule.World.Epoch;
        var generation = harness.Schedule.World.WorldGeneration;
        var installs = 1;

        async Task Install(WorkshopCommandKind kind, bool authored, WorkshopConstruction? construction = null)
        {
            var response = await harness.Execute(kind, construction);
            Assert.True(response.Result == new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                $"{kind} returned {response.Result.Outcome}/{response.Result.Reason} with the Animation consumer withheld");
            AssertInstalled(kind.ToString(), authored);
        }

        void AssertInstalled(string transition, bool authored)
        {
            installs++;
            var world = harness.Schedule.World;
            Assert.True(world.Epoch.Value > projection.Value, $"{transition}: the projection did not increase past {projection.Value}");
            Assert.Equal(authored ? generation.Value + 1 : generation.Value, world.WorldGeneration.Value);
            projection = world.Epoch; generation = world.WorldGeneration;
        }

        await Install(WorkshopCommandKind.Construct, authored: true, TennisBallTests.Scene(TennisBallTests.Ball(y: 3)) with { Settings = settings });
        await Install(WorkshopCommandKind.Run, authored: false);
        var started = harness.Committed.Tick;
        await harness.Advance(30);
        Assert.Equal(started.Value + 30, harness.Committed.Tick.Value);
        await Install(WorkshopCommandKind.Pause, authored: false);
        var paused = harness.Committed.Tick;
        await Install(WorkshopCommandKind.Step, authored: false);
        Assert.Equal(paused.Value + 1, harness.Committed.Tick.Value);
        await Install(WorkshopCommandKind.Resume, authored: false);
        var limit = settings.RunTickLimit;
        await harness.Advance(checked((int)(limit - harness.Committed.Tick.Value)));
        Assert.Equal(limit, harness.Committed.Tick.Value);
        var completed = await harness.CompleteRun();
        Assert.Equal(WorkshopSimulationPhase.Completed, completed.Phase);
        Assert.Equal(WorldPlayback.Completed, harness.Schedule.World.Playback);
        AssertInstalled("autonomous completion", authored: false);
        await Install(WorkshopCommandKind.Reset, authored: true);
        Assert.Equal(0UL, harness.Committed.Tick.Value);

        // Precondition that the consumer really was withheld: two controls per install reached the harness buffer and nothing else,
        // and the Animation worker never installed a world.
        Assert.Equal(2 * installs, withheldControls.Count);
        Assert.NotEmpty(withheldReads);
        Assert.Equal(0UL, harness.Animation.EventEpoch.Value);
    }

    /// <summary>OW-2. A withheld session (Balloon and an enabled Battery) runs, switches the Battery's <c>enabled</c> run control off and
    /// pauses, while every Animation control and read is buffered. The consumer then returns: the buffered controls are delivered in order
    /// and the latest-read slot is offered, as the real Animation worker's Service turn offers it. Defects excluded: a returning consumer
    /// stuck on an old epoch, refusing a Pause it reaches with reads missed, replaying a stale read, taking a read before its Commit, or
    /// crashing on a retired install's read. Admissions, identities and epochs are exact. The drawn values are evaluated by the production
    /// declared-presentation mapping over the read the real worker adopted and over the stale one (the worker's own evaluation leaves through
    /// a JSImport the test process cannot run; <see cref="BalloonArtTests"/> records the same boundary). Balloon radius within 0.1 mm (a
    /// visibly wrong envelope differs by at least 117 mm); Battery channels within 1/255 (its From and To ends differ by at least 33/255).</summary>
    [Fact]
    public async Task AReturningConsumerAdoptsTheCurrentEpochAndItsNewestRead()
    {
        const float RadiusTolerance = 1e-4f, ChannelTolerance = 1f / 255f;
        var controls = new List<byte[]>();
        var reads = new List<WorkshopPhysicalPublication>();
        var settings = WorkshopCadenceSettings.Default();
        var balloon = BalloonTests.Balloon(id: 1, y: 3, radius: .36f);
        var battery = PlacedParts.Battery(new(7), 3, 3, 0);
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings, h =>
        {
            h.ScheduleControl = (bytes, recipient) => { if (recipient == WorkshopRuntimeRole.Animation) controls.Add(bytes); };
            h.AnimationReadDelivery = reads.Add;
        });
        Require(await harness.Execute(WorkshopCommandKind.Construct, TennisBallTests.Scene(balloon, battery)));
        Require(await harness.Execute(WorkshopCommandKind.Run));
        await harness.Advance(4);
        var supplied = reads[^1];
        var row = Assert.Single(harness.Simulation.Scene.RunControls);
        Require(await harness.Execute(WorkshopCommandKind.ConfigureRunControl,
            runControl: WorkshopIntegrationHarness.RunControl(row, RunControlValue.Of(ElectricalEnable.Disabled))));
        await harness.Advance(4);
        var newest = reads[^2];
        var retiredNewest = reads[^1];
        Require(await harness.Execute(WorkshopCommandKind.Pause));
        var scene = harness.Simulation.Scene;
        var generation = harness.Schedule.World.WorldGeneration;
        Assert.All(reads, read => Assert.True(read.Committed));
        Assert.Equal(0UL, harness.Animation.EventEpoch.Value);

        // Initialize, Construct, Run and Pause each sent Prepare then Commit; the consumer saw none of them.
        Assert.Equal(8, controls.Count);
        foreach (var control in controls.Take(5)) harness.DeliverAnimationControl(control);
        Assert.Equal(CommittedReadAdmission.Held, harness.DeliverAnimationRead(newest.Read));
        harness.DeliverAnimationControl(controls[5]);
        Assert.Equal(CommittedReadAdmission.Adopted, harness.DeliverAnimationRead(newest.Read));
        Assert.Equal(CommittedReadAdmission.Superseded, harness.DeliverAnimationRead(supplied.Read));
        harness.DeliverAnimationControl(controls[6]);
        harness.DeliverAnimationControl(controls[7]);
        Assert.Equal(generation, harness.Animation.EventEpoch);
        Assert.True(retiredNewest.Response.Publication.Value > newest.Response.Publication.Value);
        Assert.Equal(CommittedReadAdmission.Superseded, harness.DeliverAnimationRead(retiredNewest.Read));

        // The adopted read draws the Battery terminal at its declared From end (supply off); the stale read draws its To end.
        var terminal = scene.Presentation.Single(track => track.Owner == battery.Id &&
            track.Declaration.Driver == PresentationDriver.CommittedSupply && track.Declaration.Property == PresentationProperty.AlbedoBlue);
        Assert.True(MathF.Abs(Drawn(newest, battery.Id, terminal.Binding) - terminal.Declaration.From) <= ChannelTolerance,
            "the adopted read draws the supplied terminal");
        Assert.True(MathF.Abs(Drawn(supplied, battery.Id, terminal.Binding) - terminal.Declaration.To) <= ChannelTolerance,
            "precondition: the stale read draws the terminal supplied");
        var envelope = scene.Presentation.Single(track => track.Owner == balloon.Id &&
            track.Declaration.Driver == PresentationDriver.CommittedGasRadius && track.Declaration.Property == PresentationProperty.UniformScale);
        var collider = Assert.Single(scene.Physics.Colliders.ToArray(), c => c.Body == balloon.Id).Radius.Value;
        Assert.True(MathF.Abs(Drawn(newest, balloon.Id, envelope.Binding) - collider) <= RadiusTolerance,
            $"the envelope is drawn at {Drawn(newest, balloon.Id, envelope.Binding)} m, not at its collider's {collider} m");

        float Drawn(WorkshopPhysicalPublication publication, GpuBodyId owner, int binding)
        {
            var presentation = new WorkshopDeclaredPresentation(new AnimationServices(), scene, publication.Response);
            var time = AnimationTestTime.Seconds(publication.Response.Read.Tick.Value * settings.PhysicalStepsPerCommit / 480.0);
            return BitConverter.UInt32BitsToSingle(Assert.Single(presentation.Advance(time),
                sample => sample.Owner == owner && sample.Binding == binding).Value.CanonicalBits);
        }
    }

    /// <summary>OW-8. A Run reaches its tick limit while the Animation consumer lags: it adopted an early read and the rest are held
    /// back, so it is several publications behind when the completion Prepare and Commit arrive (controls flow in order). Defect
    /// excluded: a lagging renderer faulting when a puzzle run completes. The completed read is Adopted; a Running read of the retired
    /// Run install is then Superseded. Control: a completed read whose endpoint differs from the unconsumed autonomous Commit is refused
    /// with its typed error. Identities exact.</summary>
    [Fact]
    public async Task ALaggingConsumerAdoptsTheRunsCompletion()
    {
        var reads = new List<WorkshopPhysicalPublication>();
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings, h => h.AnimationReadDelivery = reads.Add);
        Require(await harness.Execute(WorkshopCommandKind.Construct, TennisBallTests.Scene(TennisBallTests.Ball(y: 3)) with { Settings = settings }));
        Require(await harness.Execute(WorkshopCommandKind.Run));
        await harness.Advance(2);
        Assert.Equal(CommittedReadAdmission.Adopted, harness.DeliverAnimationRead(reads[^1].Read));
        var adopted = reads.Count;
        await harness.Advance(checked((int)(settings.RunTickLimit - harness.Committed.Tick.Value)));
        Assert.True(reads.Count - adopted >= 3, "precondition: the consumer is several publications behind");
        var lagging = reads[adopted];

        var completed = await harness.CompleteRun();
        Assert.Equal(WorkshopSimulationPhase.Completed, completed.Phase);
        var completion = reads[^1];
        Assert.Equal(WorkshopSimulationPhase.Completed, completion.Response.Phase);
        var changed = completion.Response with
        {
            Read = completion.Response.Read with { Revision = new(completion.Response.Read.Revision.Value + 1) }
        };
        Assert.Equal("Physical completion must match its unconsumed autonomous Commit.", Assert.Throws<ArgumentException>(
            () => harness.DeliverAnimationRead(WorkshopWireFlatBuffers.EncodeResponse(changed))).Message);
        Assert.Equal(CommittedReadAdmission.Adopted, harness.DeliverAnimationRead(completion.Read));
        Assert.Equal(CommittedReadAdmission.Superseded, harness.DeliverAnimationRead(lagging.Read));
        Assert.Equal(harness.Schedule.World.WorldGeneration, harness.Animation.EventEpoch);
    }

    /// <summary>OW-3, managed leg. The browser client reports that its qualified Animation worker failed and was retired. Defect
    /// excluded: a cosmetic worker crash ending a puzzle run, or passing unrecorded. Exactly one presentation fault is recorded (still a
    /// fault, so close checks flag it), the transport stays ready, and the session goes on to construct and run. The browser leg
    /// (terminate only the Animation worker, keep reads flowing, post no later control) is
    /// <c>workshop-client-lifecycle.test.ts</c> "an Animation failure retires only the Animation consumer".</summary>
    [Fact]
    public async Task AnAnimationRetirementRecordsOnePresentationFaultAndKeepsTheSession()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.RetireAnimation("Animation worker failed.");
        var fault = Assert.Single(client.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
        Assert.Equal((WorkshopFaultKind.Fault, FaultSite.Presentation), (fault.Kind, fault.Site));
        Assert.Contains("Animation worker failed.", fault.Detail, StringComparison.Ordinal);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
        Assert.True((await client.Execute(WorkshopCommandKind.Construct,
            TennisBallTests.Scene(TennisBallTests.Ball(y: 3)))).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
    }

    private static void Require(WorkshopResponse response) =>
        Assert.True(response.Result == new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            $"{response.Kind} returned {response.Result.Outcome}/{response.Result.Reason}");
}
