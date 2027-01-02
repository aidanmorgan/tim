using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK rows 13, 14 and 18: a page that was held up for longer than the ring of ticks reaches back. The ticks in
/// between are gone, and that ends nothing: the next message carries the tick it belongs to.</summary>
public sealed class SleepingPageTests
{
    /// <summary>More ticks than the ring holds at the default rate, so the page has lost some for good.</summary>
    private static readonly int Asleep = WorkshopTickRing.Depth(WorkshopCadenceSettings.Default().SimulationRate) + 10;

    /// <summary>The page looks back over a fifth of a second, and ticks go on being written while it copies one. Too few slots would
    /// make the picture jump; a ring of half a second and more would only cost memory.</summary>
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void TheRingHoldsAFifthOfASecondWithRoomForTheWriter(SimulationCadence cadence)
    {
        var rate = (WorkshopCadenceSettings.Default() with { Simulation = cadence }).SimulationRate;
        var second = rate.Numerator / (double)rate.Denominator;
        Assert.InRange(WorkshopTickRing.Depth(rate), second / 5 + 2, second / 2);
    }

    private static async Task<WorkshopActivationAnimationTests.NativeClient> RunningAsleep()
    {
        var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        Assert.True((await transport.Client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        await transport.AdvanceWithoutDelivery(Asleep);
        Assert.Equal(1UL, Shown(transport).Read.Tick.Value);
        return transport;
    }

    private static WorkshopResponse Shown(WorkshopActivationAnimationTests.NativeClient transport)
    {
        var observation = transport.Client.Observation;
        return observation.Query(observation.Session, WorkshopObservationQuery.Committed).Value;
    }

    [Fact]
    public async Task PauseAfterLostTicksStopsAtTheTickItNamesAndTheRunGoesOn()
    {
        await using var transport = await RunningAsleep();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        Assert.Equal(WorkshopSimulationPhase.Paused, Shown(transport).Phase);
        Assert.Equal((ulong)Asleep + 1, Shown(transport).Read.Tick.Value);

        Assert.True((await client.Execute(WorkshopCommandKind.Resume)).Applicable);
        await transport.Advance(1);
        Assert.Equal((ulong)Asleep + 2, Shown(transport).Read.Tick.Value);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
    }

    [Fact]
    public async Task ResetAfterLostTicksOpensTheMachineAndTheNextRunIsHeard()
    {
        await using var transport = await RunningAsleep();
        var client = transport.Client;
        var ended = client.Epoch;
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        Assert.Equal(WorkshopSimulationPhase.Building, Shown(transport).Phase);
        Assert.Equal(0UL, Shown(transport).Read.Tick.Value);
        Assert.True(client.Epoch.Value > ended.Value);
        var opened = transport.FrameUntil(_ => true);
        Assert.Equal((client.Epoch, default), (opened.World, opened.Moment));

        // The bench takes an edit and its Save, as after any other Reset.
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(WeightTests.Placed(2, 0, 2.4f, 0, 4f))));
        var saved = await client.Execute(WorkshopCommandKind.Save);
        Assert.Equal((WorkshopCommandOutcome.Applied, true), (saved.Response.Result.Outcome, saved.Applicable));
        Assert.Equal((1, new GpuBodyId(2)), (saved.Response.Read.Bodies.Count, saved.Response.Read.Bodies[0].Body.Id));

        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        Assert.Equal(1UL, Shown(transport).Read.Tick.Value);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
    }

    [Fact]
    public async Task ARunThatEndsWhileThePageSleepsIsShownFinished()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var limit = transport.Schedule.Settings.RunTickLimit;
        await transport.AdvanceWithoutDelivery(checked((int)limit - 1));
        await transport.CompleteRun();
        Assert.Equal(WorkshopSimulationPhase.Completed, Shown(transport).Phase);
        Assert.Equal(limit, Shown(transport).Read.Tick.Value);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
    }

    /// <summary>The attempt after the lost ticks fails. The page says so and shows the machine at its last good tick; a machine that was
    /// only refused memory runs on.</summary>
    [Theory]
    [InlineData(WorkshopCommandOutcome.Rejected)]
    [InlineData(WorkshopCommandOutcome.Faulted)]
    public async Task AFailedAttemptAfterLostTicksShowsTheLastGoodTick(WorkshopCommandOutcome outcome)
    {
        await using var transport = await RunningAsleep();
        transport.CorruptNextPhysicalCandidate = outcome == WorkshopCommandOutcome.Rejected
            ? _ => throw new WorkshopStorageException("Native tick storage refused.")
            : bytes => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
        var failed = await transport.AdvanceFault();
        Assert.Equal(outcome, failed.Result.Outcome);
        transport.DeliverRead(failed);
        Assert.Equal((ulong)Asleep + 1, Shown(transport).Read.Tick.Value);
        Assert.Equal(outcome, Shown(transport).Result.Outcome);
        Assert.Equal(outcome == WorkshopCommandOutcome.Faulted ? WorkshopSimulationPhase.Faulted : WorkshopSimulationPhase.Running,
            Shown(transport).Phase);

        if (outcome == WorkshopCommandOutcome.Faulted) return;
        transport.CorruptNextPhysicalCandidate = null;
        await transport.Advance(1);
        Assert.Equal((ulong)Asleep + 2, Shown(transport).Read.Tick.Value);
    }

    /// <summary>A Weight on a rope whose machine runs, and a page that draws it a little behind the newest tick.</summary>
    internal static async Task<WorkshopActivationAnimationTests.NativeClient> Drawn()
    {
        var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0f, 6f, 0f, 0f, 0f, 0f, 1f);
        var rope = new WorkshopConnection(new(1), new PortId("Tie"), new(2), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(anchor, WeightTests.Placed(2, 0, 2.4f, 0, 4f)), Connections: new(rope)));
        Assert.True((await transport.Client.Execute(WorkshopCommandKind.Run)).Applicable);
        for (var tick = 0; tick < 40; tick++)
        {
            await transport.AdvanceWithoutDelivery();
            transport.FrameNow(out _);
        }
        return transport;
    }

    private static ulong TickOf(WorkshopPresentationSample sample) => sample.Moment.Ordinal / WorkshopCadenceSettings.Default().PhysicalStepsPerCommit;

    /// <summary>The rope is whole until the picture comes to the tick of the cut, and cut from then on, also when that tick is never drawn.</summary>
    /// <param name="passedOver">More ticks at once than the picture is behind; with 41 the tick of the cut is lost from the ring.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(41)]
    public async Task ACutIsShownByThePictureThatPassedOverItsTick(int passedOver)
    {
        await using var transport = await Drawn();
        var span = Assert.Single(transport.Committed.Presentation.Ropes.ToArray()).Id;
        Assert.Equal(WorkshopCommandOutcome.Applied, (await transport.Client.Execute(WorkshopCommandKind.CutRope, cut: span)).Response.Result.Outcome);
        await transport.AdvanceWithoutDelivery();
        var cut = transport.Committed.Tick.Value;
        Assert.Equal(RopeIntegrity.Cut, Assert.Single(transport.Committed.Presentation.Ropes.ToArray()).Integrity);

        Assert.True(transport.FrameNow(out var before));
        Assert.True(TickOf(before) < cut, "precondition: the picture is behind the cut");
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(before.Presentation.Ropes.ToArray()).Integrity);
        await transport.AdvanceWithoutDelivery(passedOver);
        Assert.True(transport.FrameNow(out var after));
        Assert.True(TickOf(after) > cut, "precondition: the picture passed over the tick of the cut");
        Assert.Equal(RopeIntegrity.Cut, Assert.Single(after.Presentation.Ropes.ToArray()).Integrity);
        Assert.Equal(WorkshopTransportState.Ready, transport.Client.TransportState);
    }

    /// <summary>The state that the picture shows is that of a standing machine only at its last tick. The answer to the press itself comes at
    /// once. Defect excluded: the parts jump over their last ticks, or stand by name while they still move.</summary>
    [Theory]
    [InlineData(WorkshopSimulationPhase.Paused)]
    [InlineData(WorkshopSimulationPhase.Faulted)]
    public async Task TheShownStateIsThatOfAStandingMachineOnlyAtItsLastTick(WorkshopSimulationPhase end)
    {
        await using var transport = await Drawn();
        var last = transport.Committed.Tick.Value;
        while (transport.Client.TryRead(out _)) { }
        if (end == WorkshopSimulationPhase.Paused) Assert.True((await transport.Client.Execute(WorkshopCommandKind.Pause)).Applicable);
        else
        {
            transport.CorruptNextPhysicalCandidate = bytes => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
            transport.DeliverRead(await transport.AdvanceFault());
        }

        var drawn = new List<ulong>();
        WorkshopResponse told = default;
        for (var frame = 0; frame < 100 && told.Phase != end; frame++)
        {
            transport.StallBrowser(1000 / 240d);
            if (transport.FrameNow(out var sample)) drawn.Add(TickOf(sample));
            if (transport.Client.TryRead(out var read)) told = read;
            Assert.True(told.Phase != end || drawn[^1] == last, $"{end} was told at tick {drawn.LastOrDefault()} of {last}");
        }
        Assert.Equal((end, last), (told.Phase, told.Read.Tick.Value));
        Assert.True(drawn[0] < last, "precondition: the picture was behind");
    }
}
