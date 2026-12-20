using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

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
}
