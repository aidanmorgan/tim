using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

public sealed class WorkshopIntegrationHarnessTests
{

    [Fact]
    public async Task FailedFactoryAcquisitionReleasesItsWorkerAndPreservesTheRefusal()
    {
        WorkshopIntegrationHarness? acquired = null;
        var invalid = WorkshopCadenceSettings.Default() with { Simulation = (SimulationCadence)0 };
        await Assert.ThrowsAnyAsync<ArgumentException>(() => WorkshopIntegrationHarness.Initialized(invalid, value => acquired = value));
        var partial = Assert.IsType<WorkshopIntegrationHarness>(acquired);
        Assert.Throws<InvalidOperationException>(() => partial.Simulation);
        await AssertReleased(partial);

        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"), new(1), 0, 3, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0, 3.6f, 0, 0, 0, 0, 1);
        var overlap = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(pipe, ball));
        var refusal = await Assert.ThrowsAsync<WorkshopEditRejectedException>(() =>
            WorkshopIntegrationHarness.Building(overlap, value => acquired = value));
        Assert.Equal(WorkshopEditRejection.InitialOverlap, refusal.Reason);
        // The compile's own trace survives cleanup. Its entry point is named: optimized code inlines the small calls below it.
        Assert.Contains(nameof(WorkshopSceneCompiler), refusal.StackTrace);
        Assert.False(refusal.Data.Contains(WorkshopIntegrationHarness.CleanupFailureDiagnostic));
        var rejected = Assert.IsType<WorkshopIntegrationHarness>(acquired);
        Assert.Equal(WorkshopSimulationPhase.Disposed, rejected.Simulation.Phase);
        await AssertReleased(rejected);
    }

    [Fact]
    public async Task AcquiredObserverFailureStillReleasesTheFactoryOwnedDevice()
    {
        WorkshopIntegrationHarness? acquired = null;
        var original = new InvalidOperationException("observer refused acquisition");
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default(), value =>
            {
                acquired = value;
                throw original;
            }));
        Assert.Same(original, failure);
        await AssertReleased(Assert.IsType<WorkshopIntegrationHarness>(acquired));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulFactoryTransfersLiveOwnershipToItsCaller(bool running)
    {
        var construction = Bench(SimulationCadence.Hz120);
        WorkshopIntegrationHarness? harness = null;
        try
        {
            if (running) harness = await WorkshopIntegrationHarness.Running(construction);
            else harness = await WorkshopIntegrationHarness.Building(construction);
            Assert.Equal(running ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Building, harness.Simulation.Phase);
            Assert.NotNull(harness.Publication.Memory);
            await harness.Device.Prepare();
        }
        finally { if (harness is not null) await harness.DisposeAsync(); }
        Assert.NotNull(harness);
        Assert.Equal(WorkshopSimulationPhase.Disposed, harness.Simulation.Phase);
        await AssertReleased(harness);
    }

    private static async Task AssertReleased(WorkshopIntegrationHarness harness)
    {
        Assert.Null(harness.Publication.Memory);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => harness.Device.Prepare());
        var sequence = harness.Latest.Sequence;
        await harness.DisposeAsync();
        Assert.Equal(sequence, harness.Latest.Sequence);
        Assert.Null(harness.Publication.Memory);
    }

    [Fact]
    public async Task SuccessiveCadenceCommandsPublishNewAuthorityAndDriveTheRealWorld()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Bench(SimulationCadence.Hz120));
        var authority = harness.Latest.Cadence;
        foreach (var cadence in new[] { SimulationCadence.Hz60, SimulationCadence.Hz240 })
        {
            var settings = harness.Construction.Settings with { Simulation = cadence };
            var response = await harness.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
            Assert.Equal(WorkshopCommandOutcome.Applied, response.Result.Outcome);
            Assert.Equal(settings, harness.Construction.Settings);
            Assert.True(response.Cadence.Value > authority.Value);
            Assert.Equal(response.Cadence, harness.Schedule.Revision);
            authority = response.Cadence;
            await harness.Run();
            var before = harness.Time.Nanoseconds;
            await harness.Advance(2 * (int)settings.SimulationRate.Numerator);
            Assert.Equal(2_000_000_000, harness.Time.Nanoseconds - before);
            Assert.True(harness.Committed.Presentation.Actuators[0].Coordinate > 1.3f);
            await harness.Reset();
        }
    }

    [Fact]
    public async Task RetransmissionCannotRewindObservationOrConsumeTheNextCommand()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Bench(SimulationCadence.Hz120));
        var run = harness.Command(WorkshopCommandKind.Run);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(run)).Result.Outcome);
        await harness.Advance(30);
        var pause = harness.Command(WorkshopCommandKind.Pause);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(pause)).Result.Outcome);
        var paused = harness.Latest;
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(run)).Result.Outcome);
        Assert.Equal(paused, harness.Latest);
        var resume = harness.Command(WorkshopCommandKind.Resume);
        Assert.True(resume.Sequence.Value > pause.Sequence.Value);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(resume)).Result.Outcome);
        await harness.Advance(1);
        Assert.Equal(paused.Read.Tick.Value + 1, harness.Committed.Tick.Value);
        Assert.Equal(WorkshopSimulationPhase.Running, harness.Latest.Phase);
    }

    [Fact]
    public async Task UndefinedWireKindAndRevisionEnumNeverReachTheAdmittedWorld()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Bench(SimulationCadence.Hz120));
        var before = harness.Committed;
        var command = harness.Command(WorkshopCommandKind.Run);
        byte[] Invalid(uint kind, uint revision)
        {
            var builder = new Google.FlatBuffers.FlatBufferBuilder(128);
            var session = new byte[RuntimeSessionId.ByteLength]; command.Session.WriteTo(session);
            var vector = CuriousContraptions.Wire.WorkshopCommand.CreateSessionVectorBlock(builder, session);
            CuriousContraptions.Wire.WorkshopCommand.StartWorkshopCommand(builder);
            CuriousContraptions.Wire.WorkshopCommand.AddSequence(builder, command.Sequence.Value);
            CuriousContraptions.Wire.WorkshopCommand.AddKind(builder, (CuriousContraptions.Wire.CommandKind)kind);
            CuriousContraptions.Wire.WorkshopCommand.AddEpoch(builder, command.Epoch.Value);
            CuriousContraptions.Wire.WorkshopCommand.AddRevisionKind(builder, revision);
            CuriousContraptions.Wire.WorkshopCommand.AddRevision(builder, command.Revision.Value);
            CuriousContraptions.Wire.WorkshopCommand.AddSession(builder, vector);
            CuriousContraptions.Wire.WorkshopCommand.AddCadence(builder, command.Cadence.Value);
            CuriousContraptions.Wire.WorkshopCommand.AddProjection(builder, command.Projection.Value);
            builder.FinishSizePrefixed(CuriousContraptions.Wire.WorkshopCommand.EndWorkshopCommand(builder).Value,
                WorkshopWireFlatBuffers.FileIdentifier(CuriousContraptions.Wire.WireRootIdentifier.WorkshopCommand));
            return builder.SizedByteArray();
        }
        Assert.Equal(WireFaultReason.UnknownCommand, Assert.Throws<WireFaultException>(() =>
            harness.Router.Dispatch(Invalid(99, (uint)ExpectedRevisionKind.Exact))).Reason);
        Assert.Throws<ArgumentException>(() => harness.Router.Dispatch(Invalid((uint)WorkshopCommandKind.Run, 99)));
        Assert.Equal(before.Revision, harness.Committed.Revision);
        Assert.Equal(before.Epoch, harness.Committed.Epoch);
        Assert.Equal(WorkshopSimulationPhase.Building, harness.Simulation.Phase);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(command)).Result.Outcome);
    }
    private static WorkshopConstruction Bench(SimulationCadence cadence, bool wired = true)
    {
        var settings = WorkshopCadenceSettings.Default() with { Simulation = cadence };
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 3, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(2), 3, 3, 0);
        return new(new(2), settings, new(gate, battery), Connections: wired
            ? new(new WorkshopConnection(battery.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)) : new());
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task WiredGateOpensWhileControlStaysClosedAndLifecycleRestoresAuthoredState(SimulationCadence cadence)
    {
        var construction = Bench(cadence);
        var ticks = (int)construction.Settings.SimulationRate.Numerator;
        await using var harness = await WorkshopIntegrationHarness.Building(construction);
        var authored = harness.Committed;
        await harness.Run();
        await harness.Advance(ticks * 2);
        Assert.True(harness.Committed.Presentation.Actuators[0].Coordinate > 1.3f, "The supplied blade clears the opening.");
        Assert.NotEmpty(harness.CommittedChannels());
        Assert.Equal(2_000_000_000, harness.Time.Nanoseconds);
        var retained = harness.Committed;
        var retainedHeight = retained.Bodies[0].Body.Local.Y;
        await harness.Require(WorkshopCommandKind.Pause);
        Assert.Equal(WorkshopRejection.WrongPhase, (await harness.AdvanceOne()).Reason);
        Assert.Equal(retained.Tick, harness.Committed.Tick);
        var beforeStep = harness.Time.Nanoseconds;
        await harness.Require(WorkshopCommandKind.Step);
        Assert.Equal(retained.Tick.Value + 1, harness.Committed.Tick.Value);
        // One-way installation: Step completes without waiting for a presentation pulse.
        Assert.Equal(beforeStep, harness.Time.Nanoseconds);
        await harness.Require(WorkshopCommandKind.Resume);
        await harness.Advance(2);
        Assert.Equal(retainedHeight, retained.Bodies[0].Body.Local.Y);
        Assert.Equal(WorkshopRejection.WrongPhase, (await harness.Execute(WorkshopCommandKind.Save)).Result.Reason);
        await harness.Reset();
        await harness.Require(WorkshopCommandKind.Save);
        var saved = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(harness.Construction, new(3)));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, saved).Construction;
        Assert.Equal(construction.Instances, harness.Construction.Instances);
        Assert.Equal(construction.Connections, harness.Construction.Connections);
        Assert.Equal(0UL, harness.Committed.Tick.Value);
        Assert.Equal(authored.Bodies[0].Body.Local, harness.Committed.Bodies[0].Body.Local);
        await using var replay = await WorkshopIntegrationHarness.Running(loaded);
        await replay.Advance(2 * ticks);
        Assert.True(replay.Committed.Presentation.Actuators[0].Coordinate > 1.3f);
        await using var control = await WorkshopIntegrationHarness.Running(Bench(cadence, false));
        await control.Advance(2 * ticks);
        Assert.True(control.Committed.Presentation.Actuators[0].Coordinate < .2f, "No wire leaves the opening closed.");
    }

    [Fact]
    public async Task StaleAuthorityRefusesWithoutChangingCommittedStateAndMemoryRequiresQuietStoppedWorld()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Bench(SimulationCadence.Hz120));
        foreach (var changed in new[] { 0, 1, 2, 3 })
        {
            var command = harness.Command(WorkshopCommandKind.Run);
            command = changed switch
            {
                0 => command with { Epoch = new(command.Epoch.Value + 1) },
                1 => command with { Revision = new(command.Revision.Value + 1) },
                2 => command with { Cadence = new(command.Cadence.Value + 1) },
                _ => command with { Projection = new(command.Projection.Value + 1) }
            };
            var before = harness.Committed;
            Assert.Equal(WorkshopRejection.StaleGeneration, (await harness.Dispatch(command)).Result.Reason);
            Assert.Equal(before.Revision, harness.Committed.Revision);
            Assert.Equal(before.Tick, harness.Committed.Tick);
            Assert.Equal(WorkshopSimulationPhase.Building, harness.Latest.Phase);
        }
        var beforeInvalid = harness.Committed;
        var invalid = harness.Construction with
        {
            Revision = new(harness.Construction.Revision.Value + 1),
            Connections = new(new WorkshopConnection(new(2), new PortId("Supply"), new(999), new PortId("PowerIn"),
                WorkshopConnectionDomain.Electrical))
        };
        var refusal = await Assert.ThrowsAsync<WorkshopEditRejectedException>(() => harness.Execute(WorkshopCommandKind.Construct, invalid));
        Assert.Equal(WorkshopEditRejection.MalformedConnection, refusal.Reason);
        Assert.Equal(beforeInvalid.Revision, harness.Committed.Revision);
        Assert.Equal(beforeInvalid.Epoch, harness.Committed.Epoch);
        var measured = await harness.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(WorkshopCommandOutcome.Applied, measured.Result.Outcome);
        Assert.NotNull(measured.Memory);
        measured.Memory.Value.Validate();
        await harness.Run();
        Assert.Equal(WorkshopRejection.WrongPhase, (await harness.Execute(WorkshopCommandKind.ObserveMemory)).Result.Reason);
    }

    [Fact]
    public async Task RunCommitRebindsTheNativeEvaluatorBeforeItsHeldTerminal()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Bench(SimulationCadence.Hz120))).Applicable);
        var evaluator = transport.Presentation;
        var building = evaluator.Endpoint;
        Assert.Equal(WorkshopSimulationPhase.Building, building.Phase);
        var receipt = client.Observation.Receipts(building.Session, default).Value![^1];
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkshopResponse? reserved = null;
        transport.TerminalReservation = (bytes, _, _) =>
        {
            Assert.Null(reserved);
            var terminal = WorkshopWireFlatBuffers.DecodeResponse(bytes);
            var active = transport.Schedule;
            var endpoint = evaluator.Endpoint;
            // Terminal formation precedes the native harness's own ACK acceptance as well as the Browser take.
            Assert.Equal(building.Projection, transport.LatestWorkerRead.Projection);
            Assert.Same(evaluator, transport.Presentation);
            Assert.NotEqual(building.Projection, endpoint.Projection);
            Assert.Equal(active.World.Epoch, endpoint.Projection);
            Assert.Equal(active.World.WorldGeneration, endpoint.Read.Epoch);
            Assert.Equal(WorkshopSimulationPhase.Running, endpoint.Phase);
            Assert.Equal(endpoint.Sequence, terminal.Sequence);
            Assert.Equal(endpoint.Projection, terminal.Projection);
            Assert.Equal(endpoint.Read.PhysicalRevision, terminal.Read.PhysicalRevision);
            Assert.Contains(evaluator.Advance(new PhysicalTime(active.World.AnchorTick.Value * active.Settings.PhysicalStepsPerCommit)),
                sample => sample.Owner == new GpuBodyId(1));
            reserved = terminal;
        };
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrived;
        var run = client.Execute(WorkshopCommandKind.Run);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        var sequence = client.Pending!.Value.Sequence;
        try
        {
            Assert.Same(arrived.Task, await Task.WhenAny(arrived.Task, run).WaitAsync(timeout, cancellation));
            var terminal = Assert.IsType<WorkshopResponse>(reserved);
            Assert.False(run.IsCompleted);
            Assert.Equal(sequence, terminal.Sequence);
            Assert.Equal(terminal.Projection, evaluator.Endpoint.Projection);
            Assert.Equal(terminal.Read.PhysicalRevision, evaluator.Endpoint.Read.PhysicalRevision);
            Assert.Equal(receipt, client.Observation.Receipts(building.Session, default).Value![^1]);
            Assert.DoesNotContain(sequence, transport.CompletedAcknowledgements);
        }
        finally
        {
            transport.TerminalReservation = null;
            if (arrived.Task.IsCompletedSuccessfully) transport.ReleaseAcknowledgement();
        }
        var completed = await run.WaitAsync(timeout, cancellation);
        Assert.True(completed.Applicable);
        Assert.Equal(sequence, completed.Response.Sequence);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), completed.Response.Result);
        Assert.Single(transport.CompletedAcknowledgements, completedSequence => completedSequence == sequence);
        Assert.Equal(sequence, client.Observation.Receipts(building.Session, default).Value![^1].Sequence);

        await transport.Advance(1);
        Assert.Same(evaluator, transport.Presentation);
        Assert.Equal(completed.Response.Projection, evaluator.Endpoint.Projection);
        Assert.True(evaluator.Endpoint.Read.Tick.Value > completed.Response.Read.Tick.Value);
        Assert.Equal(transport.LatestWorkerRead.Read.PhysicalRevision, evaluator.Endpoint.Read.PhysicalRevision);
        Assert.Contains(evaluator.Advance(new PhysicalTime(evaluator.Endpoint.Read.Tick.Value * transport.Schedule.Settings.PhysicalStepsPerCommit)),
            sample => sample.Owner == new GpuBodyId(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResetCommitReachesEachActualRecipientIndependently(bool browserFirst)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var bench = Bench(SimulationCadence.Hz120);
        Assert.True((await transport.Construct(bench)).Applicable);
        var settings = bench.Settings with { Presentation = PresentationCadence.Hz30, PresentationRate = new(30, 1) };
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var now = new ElapsedNanoseconds(transport.WorkerNow().Value);
        // Reset at a lattice deadline leaves a full presentation period before its first eligible frame.
        var next = WorkshopPulse.Deadline(settings.PresentationRate, new(WorkshopPulse.Due(settings.PresentationRate, now).Value + 1));
        transport.AdvanceWorkerClock(next.Value - now.Value);
        transport.AdvanceBrowserClockTo(transport.WorkerNow());
        var previousFrame = transport.FrameNumber;
        var incumbent = client.Epoch;
        Assert.Equal(incumbent, transport.Animation.EventEpoch);
        WorkshopResponse prepared = default;
        transport.BeforePrepareEndpoint = (endpoint, _) => prepared = endpoint;
        var commitReached = new TaskCompletionSource<ScheduleControlHeader>(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminalArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ingress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action? releaseAnimationCommit = null;
        // Browser-bound controls and acknowledgements stay ordered, so the acknowledgement is held behind a withheld browser
        // Commit; nothing orders it behind the Animation's Commit.
        transport.HoldPreparation = !browserFirst;
        if (!browserFirst) transport.BeforeTerminalIngress = _ => ingress.Task;
        transport.AnimationScheduleDelivery = bytes =>
        {
            var header = WorkshopScheduleWire.ReadHeader(bytes);
            if (header.Kind != ScheduleControlKind.Commit)
            {
                transport.DeliverAnimationControl(bytes);
                return;
            }
            void DeliverCommit() => transport.DeliverAnimationControl(bytes);
            if (browserFirst) releaseAnimationCommit = DeliverCommit;
            else DeliverCommit();
            commitReached.SetResult(header);
        };
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = terminalArrived;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        var prior = client.Observation.Receipts(client.Observation.Session, default).Value![^1];
        try
        {
            Assert.Same(commitReached.Task, await Task.WhenAny(commitReached.Task, terminalArrived.Task, reset)
                .WaitAsync(timeout, cancellation));
            var commit = await commitReached.Task;
            Assert.Equal(prepared.Projection, commit.Projection);
            Assert.NotEqual(incumbent, prepared.Read.Epoch);
            Assert.Contains(commit with { Kind = ScheduleControlKind.Prepare }, transport.ScheduleControls);
            Assert.Contains(commit with { Kind = ScheduleControlKind.Prepare, Recipient = WorkshopRuntimeRole.Browser }, transport.ScheduleControls);
            if (browserFirst)
            {
                Assert.Equal(prepared.Read.Epoch, client.Epoch);
                // A prepared recipient withholds its event ring until its own Commit.
                Assert.Equal(default, transport.Animation.EventEpoch);
                // One-way: the reset's acknowledgement reaches the browser while the Animation Commit is still undelivered.
                Assert.Same(terminalArrived.Task, await Task.WhenAny(terminalArrived.Task, reset).WaitAsync(timeout, cancellation));
                Assert.Equal(default, transport.Animation.EventEpoch);
                Assert.NotNull(releaseAnimationCommit);
                releaseAnimationCommit();
            }
            else
            {
                Assert.Equal(incumbent, client.Epoch);
                Assert.Equal(prepared.Read.Epoch, transport.Animation.EventEpoch);
                transport.CompletePreparation();
                Assert.Equal(prepared.Read.Epoch, client.Epoch);
                ingress.SetResult();
                Assert.Same(terminalArrived.Task, await Task.WhenAny(terminalArrived.Task, reset).WaitAsync(timeout, cancellation));
            }
            Assert.Equal(prepared.Read.Epoch, client.Epoch);
            Assert.Equal(prepared.Read.Epoch, transport.Animation.EventEpoch);
            // The installation needs no presented frame before its acknowledgement.
            Assert.Equal(previousFrame, transport.FrameNumber);
            Assert.Equal(prior, client.Observation.Receipts(client.Observation.Session, default).Value![^1]);
            Assert.DoesNotContain(prepared.Sequence, transport.CompletedAcknowledgements);
        }
        finally
        {
            transport.AnimationScheduleDelivery = null;
            transport.BeforeTerminalIngress = null;
            ingress.TrySetResult();
            transport.HoldPreparation = false;
            if (terminalArrived.Task.IsCompletedSuccessfully) transport.ReleaseAcknowledgement();
        }

        var result = await reset.WaitAsync(timeout, cancellation);
        Assert.True(result.Applicable);
        Assert.Equal(prepared.Sequence, result.Response.Sequence);
        Assert.Equal(prepared.Projection, result.Response.Projection);
        Assert.Equal((prepared.Read.Epoch, prepared.Read.Tick), (result.Response.Read.Epoch, result.Response.Read.Tick));
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), result.Response.Result);
        Assert.Single(transport.CompletedAcknowledgements, sequence => sequence == prepared.Sequence);
        var run = await client.Execute(WorkshopCommandKind.Run).WaitAsync(timeout, cancellation);
        Assert.True(run.Applicable);
        await transport.Advance(1);
        Assert.Equal(prepared.Read.Epoch, transport.Animation.EventEpoch);
        Assert.Equal(run.Response.Projection, transport.Presentation.Endpoint.Projection);
        Assert.True(transport.Presentation.Endpoint.Read.Tick.Value > run.Response.Read.Tick.Value);
    }

    [Fact]
    public async Task PreparedResetAbortPreservesTheNativeAnimationEndpoint()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Bench(SimulationCadence.Hz120))).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var evaluator = transport.Presentation;
        var incumbent = evaluator.Endpoint;
        Assert.Equal(incumbent.Read.Epoch, transport.Animation.EventEpoch);
        byte[]? unmatchedCommit = null;
        var prepared = new TaskCompletionSource<WorkshopResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.AfterRecipientPrepared = endpoint =>
        {
            prepared.SetResult(endpoint);
            return new(release.Task);
        };

        transport.AnimationScheduleDelivery = bytes =>
        {
            var header = WorkshopScheduleWire.ReadHeader(bytes);
            if (header.Kind == ScheduleControlKind.Prepare)
            {
                var endpoint = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(
                    WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes));
                unmatchedCommit = EncodeMatchingCommit(header, endpoint, transport.InstalledScene.Settings);
                RefuseUnmatchedCommit(unmatchedCommit);
            }
            transport.DeliverAnimationControl(bytes);
        };
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            Assert.Same(prepared.Task, await Task.WhenAny(prepared.Task, reset).WaitAsync(timeout, cancellation));
            var candidate = await prepared.Task;
            var prepare = Assert.Single(transport.ScheduleControls, control => control.Kind == ScheduleControlKind.Prepare &&
                control.Recipient == WorkshopRuntimeRole.Animation && control.Projection == candidate.Projection);
            var browser = prepare with { Recipient = WorkshopRuntimeRole.Browser };
            Assert.Equal(WorkshopSimulationPhase.Building, candidate.Phase);
            Assert.NotEqual(incumbent.Read.Epoch, candidate.Read.Epoch);
            Assert.Contains(browser, transport.ScheduleControls);
            Assert.Equal(default, transport.Animation.EventEpoch);
            AssertIncumbent();

            var target = client.Pending!.Value;
            Assert.Equal(candidate.Sequence, target.Sequence);
            var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: target).WaitAsync(timeout, cancellation);
            Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancel.Response.Result);
            Assert.Contains(prepare with { Kind = ScheduleControlKind.Abort }, transport.ScheduleControls);
            Assert.Contains(browser with { Kind = ScheduleControlKind.Abort }, transport.ScheduleControls);
            Assert.DoesNotContain(transport.ScheduleControls, control =>
                control.Projection == candidate.Projection && control.Kind == ScheduleControlKind.Commit);
            RefuseUnmatchedCommit(Assert.IsType<byte[]>(unmatchedCommit));
            AssertIncumbent();

            release.SetResult();
            var cancelled = await reset.WaitAsync(timeout, cancellation);
            Assert.Equal(candidate.Sequence, cancelled.Response.Sequence);
            Assert.Equal(new(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), cancelled.Response.Result);
            AssertIncumbent();
        }
        finally
        {
            transport.AnimationScheduleDelivery = null;
            release.TrySetResult();
        }
        await transport.Advance(1);
        Assert.Equal(incumbent.Read.Epoch, transport.Animation.EventEpoch);
        Assert.Equal(incumbent.Projection, evaluator.Endpoint.Projection);
        Assert.True(evaluator.Endpoint.Read.Tick.Value > incumbent.Read.Tick.Value);

        void RefuseUnmatchedCommit(byte[] control)
        {
            Assert.Throws<ArgumentException>(() => transport.Animation.Receive(control, transport.WorkerNow()));
            Assert.Equal(incumbent.Read.Epoch, transport.Animation.EventEpoch);
        }

        void AssertIncumbent()
        {
            Assert.Same(evaluator, transport.Presentation);
            Assert.Equal(incumbent.Phase, evaluator.Endpoint.Phase);
            Assert.Equal(incumbent.Projection, evaluator.Endpoint.Projection);
            Assert.Equal(incumbent.Read.Epoch, evaluator.Endpoint.Read.Epoch);
            Assert.Equal(incumbent.Read.Tick, evaluator.Endpoint.Read.Tick);
            Assert.Equal(incumbent.Read.PhysicalRevision, evaluator.Endpoint.Read.PhysicalRevision);
        }
    }

    private static byte[] EncodeMatchingCommit(ScheduleControlHeader prepare, WorkshopResponse endpoint, WorkshopCadenceSettings settings)
    {
        var schedule = new WorkshopSchedule(settings, endpoint.Cadence,
            new(endpoint.Read.Epoch, endpoint.Projection, endpoint.Read.Tick, WorldPlayback.Building));
        var control = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
        WorkshopScheduleWire.WriteCommit(prepare with { Kind = ScheduleControlKind.Commit }, schedule, control);
        return control;
    }

    [Fact]
    public async Task HeldInstallationOwnsBusyCancelAndDisposeWithoutWallClockWaiting()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Bench(SimulationCadence.Hz120));
        var original = harness.Construction;
        harness.HoldInstallation();
        var candidate = harness.Construction with { Revision = new(harness.Construction.Revision.Value + 1) };
        var running = harness.Execute(WorkshopCommandKind.Construct, candidate);
        Assert.False(running.IsCompleted);
        var target = harness.Executor.Pending!.Value;
        Assert.Equal(WorkshopRejection.Busy, (await harness.Execute(WorkshopCommandKind.Save)).Result.Reason);
        Assert.Equal(WorkshopRejection.AlreadyCommitted, (await harness.Execute(WorkshopCommandKind.Cancel,
            target: target with { Sequence = new(target.Sequence.Value + 1) })).Result.Reason);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.Cancel, target: target)).Result.Outcome);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await running).Result);
        Assert.Equal(WorkshopSimulationPhase.Building, harness.Simulation.Phase);
        Assert.Equal(original, harness.Construction);
        harness.HoldInstallation();
        var completed = harness.Execute(WorkshopCommandKind.Construct, candidate);
        Assert.False(completed.IsCompleted);
        harness.CompleteInstallation();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await completed).Result.Outcome);
        candidate = candidate with { Revision = new(candidate.Revision.Value + 1) };
        harness.HoldInstallation();
        var second = harness.Execute(WorkshopCommandKind.Construct, candidate);
        await harness.DisposeAsync();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Transport), (await second).Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, harness.Simulation.Phase);
    }

    [Fact]
    public async Task RealImpactDeliverySurvivesPauseAndResetRetiresItsWorld()
    {
        var bench = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 4.5f, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(new(2), 0, 3, 0)));
        await using var harness = await WorkshopIntegrationHarness.Running(bench);
        for (var tick = 0; tick < 240 && harness.Records.Count == 0; tick++) await harness.Advance(1);
        var impact = Assert.Single(harness.Records, record => record.Kind == SimulationEventKind.Impact);
        Assert.Equal(2UL, impact.Source.Value);
        Assert.Equal(1UL, impact.Other);
        float HeadScale() => Assert.Single(harness.CommittedChannels(), sample => sample.Owner == new GpuBodyId(2) && sample.Binding == 0).Value.Scale.Value;
        // The declared 0.32-second pulse compresses from 1 to 0.88. At 0.1 seconds it must visibly differ from rest;
        // a 3% scale change is deliberately much broader than a numerical curve oracle.
        await harness.AdvanceUndrained(12);
        Assert.True(HeadScale() < .97f, "The real paid impact visibly compresses the bumper head.");
        var presentation = harness.Presentation;
        var epoch = harness.Committed.Epoch;
        await harness.Require(WorkshopCommandKind.Pause);
        Assert.Same(presentation, harness.Presentation);
        Assert.True(HeadScale() < .97f, "A pause keeps the active impact cue.");
        await harness.Require(WorkshopCommandKind.Step);
        Assert.Same(presentation, harness.Presentation);
        Assert.True(HeadScale() < .97f, "Step retains the active impact cue.");
        await harness.Require(WorkshopCommandKind.Resume);
        Assert.Same(presentation, harness.Presentation);
        Assert.True(HeadScale() < .97f, "Resume continues the cue instead of restarting it from rest.");
        await harness.Reset();
        Assert.NotSame(presentation, harness.Presentation);
        Assert.Equal(1f, HeadScale());
        Assert.True(harness.Committed.Epoch.Value > epoch.Value);
        Assert.Throws<ArgumentException>(() => harness.Presentation!.AcceptEvents(new(epoch.Value, 0, [impact]), harness.Schedule.World));
        Assert.Equal(0UL, harness.Shared!.LoadWriteSequence());
    }
}

[Collection<NativeSceneCollectionDefinition>]
public sealed class WorkshopIntegrationStartupTests(NativeSceneFixture godot)
{

    [Fact]
    public async Task PresentedResetFrameUsesCompiledPoseBeforeAcknowledgementRestoresAuthoredOffset()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var scene = Scene();
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(transport.Client);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            scene.SetProcess(false);
            scene.World.SetProcess(false);
            var id = new PartId("wound_spring");
            var stock = DeclaredPhysics.Of(id);
            var bodies = stock.Presentation.Bodies.ToArray();
            var headBinding = bodies[0];
            bodies[0] = headBinding with { RestOffset = new(0f, .125f, 0f) };
            var entry = stock with { Presentation = stock.Presentation with { Bodies = bodies } };
            scene.World.Registry.Load(RuntimeTestServices.Bundle.WriteEntries(scene.World.Registry.Physics
                .Select(candidate => candidate.Metadata.Id == id.Value ? entry : candidate).ToArray()));
            using var scoped = DeclaredPhysics.Scoped([entry]);
            var instance = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
            var authored = scene.World.Construction.WithInstance(RuntimeTestServices.Bundle, instance);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.ReplaceConstruction(authored)).Result.Outcome);
            var construction = scene.World.Construction;
            var part = Assert.Single(scene.World.Parts);
            var head = part.GetNode<Node3D>(headBinding.Node);
            var span = part.GetNode<Node3D>(Assert.Single(entry.Presentation.Spans).SpanNode);
            var rest = (head.Transform, span.Transform);
            // Zero installed compression leaves the compiled head at .9 m; the .125 m offset is visible only in authored rest.
            Assert.InRange(head.Position.Y, 1.024f, 1.026f);

            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            transport.HoldNextAcknowledgement = true;
            var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            transport.NextAcknowledgementArrival = arrived;
            WorkshopResponse staged = default;
            transport.BeforePrepareEndpoint = (endpoint, _) => staged = endpoint;
            var reset = scene.World.ResetWorkshop();
            var timeout = TimeSpan.FromSeconds(5);
            var cancellation = TestContext.Current.CancellationToken;
            // One-way: the acknowledgement follows the browser's Commit without waiting for a presented frame.
            await arrived.Task.WaitAsync(timeout, cancellation);
            var schedule = transport.Schedule;
            Assert.Equal(staged.Projection, schedule.World.Epoch);
            Assert.DoesNotContain(staged.Sequence, transport.CompletedAcknowledgements);
            Assert.False(reset.IsCompleted);

            transport.AdvanceBrowserClockTo(new(transport.BrowserNow().Value + WorkshopPulse.Deadline(schedule.Settings.PresentationRate, new(1)).Value));
            scene.World._Process(0);
            Assert.InRange(head.Position.Y, .899f, .901f);
            // The span's midpoint moves half the endpoint change; a millimetre separates an authored frame from this one.
            Assert.InRange(span.Position.Y, rest.Item2.Origin.Y - .0635f, rest.Item2.Origin.Y - .0615f);
            Assert.DoesNotContain(staged.Sequence, transport.CompletedAcknowledgements);
            Assert.False(reset.IsCompleted);
            Assert.InRange(head.Position.Y, .899f, .901f);

            transport.ReleaseAcknowledgement();
            var completed = await reset.WaitAsync(timeout, cancellation);
            Assert.True(completed.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, completed.Result.Outcome);
            Assert.Single(transport.CompletedAcknowledgements, sequence => sequence == staged.Sequence);
            Assert.Equal(construction, scene.World.Construction);
            Assert.Equal(rest, (head.Transform, span.Transform));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    [Fact]
    public async Task RejectedCannonConfigurationPreservesInstallationConsumersAndUndo()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            async Task Place(PartId id, Vector3 at)
            {
                var placement = RuntimeTestServices.Placement.Compose(scene.World.Registry.Definitions, scene.World.Construction.Instances,
                    new(id, default, false), at, Quaternion.Identity);
                await scene.Ask(_ => scene.PlaceAsync(id, placement));
            }
            await Place(new("cannon"), new(0, 3, 0));
            await Place(new("battery"), new(-4, 3, 0));
            var cannon = Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[0]);
            var battery = scene.World.Construction.Instances[1];
            await scene.ChangeConnectionAsync(new(battery.Id, new PortId("Supply"), cannon.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical), true);
            var parameters = cannon.Parameters.ToDictionary();
            parameters[new("capacity")] = 60f;
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(cannon.Id, new(parameters)));
            var before = scene.World.Construction;
            var installed = harness.Simulation.Scene;
            var read = harness.Committed;
            var consumer = harness.Presentation;
            parameters[new("capacity")] = float.NaN;
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(cannon.Id, new(parameters)));
            Assert.True(HasLabel(scene, "This number is outside the range shown."));
            Assert.Equal(before.Revision, scene.World.Construction.Revision);
            Assert.Equal(before.Instances, scene.World.Construction.Instances);
            Assert.Equal(before.Connections, scene.World.Construction.Connections);
            Assert.Same(installed, harness.Simulation.Scene);
            Assert.Same(consumer, harness.Presentation);
            Assert.Equal(read.Revision, harness.Committed.Revision);
            Assert.Equal(read.Epoch, harness.Committed.Epoch);
            Assert.Equal(read.EnergyStores[0], harness.Committed.EnergyStores[0]);
            Assert.Equal(read.FiniteWorkActuators[0], harness.Committed.FiniteWorkActuators[0]);
            await scene.UndoAsync();
            // Undo restores the placed default (CAT-016 §9: capacity 114 J, charge_power 60 W), which charges full in 114 ÷ 60 = 1.9 s;
            // two seconds of Run with no clock wired reads it full.
            Assert.Equal(114f, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[0]).Parameters[new("capacity")]);
            Assert.Single(scene.World.Construction.Connections);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            await harness.Advance(240);
            Assert.Equal(114f, harness.Committed.EnergyStores[0].Energy.Value);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.ResetWorkshop()).Result.Outcome);
            Assert.Equal(0f, harness.Committed.EnergyStores[0].Energy.Value);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    // Story initial-overlap-refusal, acceptance A2 (Scene Graph & Compilation §1: an initial interpenetration rejects atomically). A
    // second ball placed one grid step (0.1 m) from the first starts deep inside it. Failure notes: a missing refusal admits two
    // instances; a refusal that faults instead of rejecting leaves the Workshop Faulted. Control: a ball placed 1 m away is admitted,
    // and two Undos return to the empty bench, so the refused placement left nothing on the Undo stack.
    [Fact]
    public async Task AnOverlappingPlacementIsRefusedAndLeavesTheConstructionUndoAndWorldUnchanged()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            async Task Place(Vector3 at)
            {
                var placement = RuntimeTestServices.Placement.Compose(scene.World.Registry.Definitions, scene.World.Construction.Instances,
                    new(new("ball"), default, false), at, Quaternion.Identity);
                await scene.Ask(_ => scene.PlaceAsync(new("ball"), placement));
            }
            await Place(new(0, 3, 0));
            var before = scene.World.Construction;
            var installed = harness.Simulation.Scene;
            var read = harness.Committed;
            await Place(new(.1f, 3, 0));
            // The status names the refusal (no ids: those stay in the cause for diagnostics); the header returns to Build Mode, not left
            // on the pending check.
            Assert.True(HasLabel(scene, "That does not fit: the Basketball would overlap another Basketball."));
            Assert.True(HasLabel(scene, "BUILD MODE"));
            Assert.False(HasLabel(scene, "ONE MOMENT"));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(before.Revision, scene.World.Construction.Revision);
            Assert.Equal(before.Instances, scene.World.Construction.Instances);
            Assert.Same(installed, harness.Simulation.Scene);
            Assert.Equal(read.Revision, harness.Committed.Revision);
            Assert.Equal(read.Epoch, harness.Committed.Epoch);
            await Place(new(1, 3, 0));
            Assert.Equal(2, scene.World.Construction.Instances.Count);
            await scene.UndoAsync();
            await scene.UndoAsync();
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    // The refusal names both parts, the edited one first, whichever of the two was on the bench before. Failure notes: naming the pair
    // in admission's own order says that the Basketball did not fit when the player placed the Wound spring, or the reverse; naming a
    // part's inner body instead of the part finds no name (the spring's moving head is a body of its own).
    [Theory]
    [InlineData("ball", 3.5f, "wound_spring", 3f, "That does not fit: the Wound spring would overlap the Basketball.")]
    [InlineData("wound_spring", 3f, "ball", 3.5f, "That does not fit: the Basketball would overlap the Wound spring.")]
    public async Task AnOverlapRefusalNamesTheEditedPartAndThePartInItsWay(string placed, float placedHeight, string edited, float editedHeight, string words)
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            await scene.Ask(_ => scene.PlaceAsync(new(placed), new(new(0, placedHeight, 0), Quaternion.Identity, null, PlacementRefusal.None)));
            Assert.Single(scene.World.Construction.Instances);
            await scene.Ask(_ => scene.PlaceAsync(new(edited), new(new(0, editedHeight, 0), Quaternion.Identity, null, PlacementRefusal.None)));
            Assert.Single(scene.World.Construction.Instances);
            Assert.True(HasLabel(scene, words));
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }


    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (var child in node.GetChildren()) { yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static bool HasLabel(Workshop scene, string text) => Descendants(scene).OfType<Label>().Any(label => label.Text == text);
    private static Workshop Scene()
    {
        var scene = new Workshop { Name = "Workshop", SaveStore = new MemoryStore() };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        return scene;
    }


    [Fact]
    public async Task ExplicitWorkshopNodesReloadAfterTheirRegistryResourcesFinalize()
    {
        for (var instance = 0; instance < 2; instance++)
        {
            var scene = Scene();
            await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
            scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
            try
            {
                godot.Tree.Root.AddChild(scene);
                await scene.Startup;
                Assert.NotNull(scene.World);
                Assert.True(scene.IsInsideTree());
            }
            finally { scene.Free(); }
            GC.Collect();
            await Task.Run(GC.WaitForPendingFinalizers, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            var errors = godot.Errors.Drain();
            Assert.True(errors.Length == 0, string.Join(System.Environment.NewLine, errors.Select(error => error.ToString())));
        }
    }

    [Fact]
    public async Task DeclaredIncompleteRopeReadsProduceDashedArtworkAndCompleteReadsRemainSolid()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            var a = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(1), 0, 6, -.18f, 0, 0, 0, 1);
            var b = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(2), 0, 3, -.18f, 0, 0, 0, 1);
            var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(a, b),
                Connections: new(RopeSections.Leg(new(a, b), new(a.Id, new PortId("Tie"), b.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope))));
            await scene.World.ReplaceConstruction(construction);
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var span = Assert.Single(compiled.TensileSpans.ToArray());
            foreach (var complete in new[] { true, false, true })
            {
                // The supported generic declaration boundary supplies open/complete rows without inventing a Guide package.
                var declaration = new PhysicsSceneDeclaration(compiled.Document, compiled.NextIdentity, compiled.Bodies,
                    compiled.Colliders, compiled.Materials, [], [], tensileSpans: [span with { Complete = complete }]);
                var source = PhysicsGpuAbi.Admission(declaration, new(1),
                    new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
                var candidate = new byte[source.Length];
                var inputs = new PhysicsTickInputs([], []);
                var engine = new CuriousContraptions.Simulation.WorkshopPhysicsEngine();
                var interactions = engine.Advance(source, candidate, inputs, PhysicsInteractionSnapshot.Empty);
                _ = PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), interactions, PhysicsInteractionSnapshot.Empty);
                var read = PhysicsGpuAbi.ReadPresentation(candidate, inputs, false);
                var rope = Assert.Single(read.Ropes.ToArray());
                Assert.Equal(complete ? RopeState.Taut : RopeState.Open, rope.State);
                scene.RefreshConnectionArtwork(read.Ropes);
                var artwork = scene.GetNode<Node3D>("WorkshopConnections");
                var meshes = artwork.GetChildren().OfType<MeshInstance3D>().ToArray();
                var strands = meshes.Where(node => node.Mesh is CylinderMesh).ToArray();
                var knots = meshes.Where(node => node.Mesh is SphereMesh).ToArray();
                Assert.NotEmpty(strands); Assert.Equal(2, knots.Length);
                Assert.All(knots, knot => Assert.True(knot.Visible));
                Assert.InRange(knots[0].Position.DistanceTo(new(rope.AttachmentA.X, rope.AttachmentA.Y, rope.AttachmentA.Z)), 0f, .01f);
                Assert.InRange(knots[1].Position.DistanceTo(new(rope.AttachmentB.X, rope.AttachmentB.Y, rope.AttachmentB.Z)), 0f, .01f);
                if (complete) Assert.All(strands, strand => Assert.True(strand.Visible));
                else
                {
                    Assert.Contains(strands, strand => strand.Visible);
                    Assert.Contains(strands, strand => !strand.Visible);
                    for (var i = 1; i < strands.Length; i++)
                        Assert.NotEqual(strands[i - 1].Visible, strands[i].Visible);
                }
            }
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshConnectionArtworkSuppressesKnotsOnPulleyGuideSocketsInBothDirections(bool reversed)
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            var a = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(1), 0, 6, -.18f, 0, 0, 0, 1);
            var pulley = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pulley"), new(2), 2, 6, 0f, 0, 0, 0, 1);
            var b = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(3), 4, 6, -.18f, 0, 0, 0, 1);
            var instances = new WorkshopInstances(a, pulley, b);
            WorkshopConnection Leg(GpuBodyId source, GpuBodyId target) =>
                RopeSections.Leg(instances, new(source, new PortId("Tie"), target, new PortId("Tie"), WorkshopConnectionDomain.Rope));
            var conn1 = reversed ? Leg(pulley.Id, a.Id) : Leg(a.Id, pulley.Id);
            var conn2 = reversed ? Leg(b.Id, pulley.Id) : Leg(pulley.Id, b.Id);
            var construction = new WorkshopConstruction(new(3), WorkshopCadenceSettings.Default(), instances,
                Connections: new([conn1, conn2]));
            await scene.World.ReplaceConstruction(construction);
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var source = PhysicsGpuAbi.Admission(compiled, new(1),
                new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            var candidate = new byte[source.Length];
            var inputs = new PhysicsTickInputs([], []);
            var engine = new CuriousContraptions.Simulation.WorkshopPhysicsEngine();
            var interactions = engine.Advance(source, candidate, inputs, PhysicsInteractionSnapshot.Empty);
            _ = PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), interactions, PhysicsInteractionSnapshot.Empty);
            var read = PhysicsGpuAbi.ReadPresentation(candidate, inputs, false);
            Assert.Equal(2, read.Ropes.Length);
            scene.RefreshConnectionArtwork(read.Ropes);
            var artwork = scene.GetNode<Node3D>("WorkshopConnections");
            var knots = artwork.GetChildren().OfType<MeshInstance3D>().Where(node => node.Mesh is SphereMesh).ToArray();
            var visibleKnots = knots.Where(k => k.Visible).ToArray();
            Assert.Equal(2, visibleKnots.Length);
            var pulleySocket = new Godot.Vector3(2f, 6.4f, 0.12f);
            Assert.DoesNotContain(visibleKnots, knot => knot.Position.DistanceTo(pulleySocket) < 0.1f);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    public async Task RopePresenterUsesCommittedKnotsAndCutStateAndRetainsNodesUntilTeardown()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        MeshInstance3D[] retained = [];
        try
        {
            await scene.Startup;
            var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(1), 0, 6, -.18f, 0, 0, 0, 1);
            var weight = WeightTests.Placed(2, 1, 2, 0, 4);
            await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(), new(anchor, weight)));
            await scene.ChangeConnectionAsync(new(anchor.Id, new PortId("Tie"), weight.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope), true);
            var link = Assert.Single(scene.World.Construction.Connections);
            void Frame() { scene.World._Process(0); scene._Process(0); }
            Frame();
            var artwork = scene.GetNode<Node3D>("WorkshopConnections");
            retained = artwork.GetChildren().OfType<MeshInstance3D>().ToArray();
            var knots = retained.Where(node => node.Mesh is SphereMesh).ToArray();
            var segments = retained.Where(node => node.Mesh is CylinderMesh).ToArray();
            Assert.Equal(2, knots.Length); Assert.NotEmpty(segments);
            // Rendered cylinders must form one connected path between the actual knots, within a 1cm artwork allowance.
            var previous = knots[0].Position;
            var pathLength = 0f;
            foreach (var node in segments)
            {
                var cylinder = (CylinderMesh)node.Mesh;
                var half = node.Quaternion * (Vector3.Up * (cylinder.Height * .5f));
                var start = node.Position - half; var end = node.Position + half;
                Assert.InRange(start.DistanceTo(previous), 0f, .01f);
                pathLength += start.DistanceTo(end); previous = end;
            }
            Assert.InRange(previous.DistanceTo(knots[1].Position), 0f, .01f);
            Assert.InRange(MathF.Abs(pathLength - link.RopeLength!.Value), 0f, .01f);
            Assert.All(knots, node => Assert.Equal(new Color("#f7cb52"), ((StandardMaterial3D)node.MaterialOverride).AlbedoColor));
            Assert.All(retained, node => Assert.True(node.Visible));
            Assert.InRange(knots[0].Position.DistanceTo(new(0, 6, 0)), 0f, .001f);
            Assert.InRange(knots[1].Position.DistanceTo(new(1, 2.57710344f, 0)), 0f, .001f);
            var authoredKnots = knots.Select(node => node.Position).ToArray();
            using (var run = new InputEventKey { Keycode = Key.Space, Pressed = true }) scene._UnhandledInput(run);
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            await harness.Advance(60); Frame();
            var committed = Assert.Single(scene.World.WorkshopRead.Presentation.Ropes.ToArray());
            var expected = new[] { committed.AttachmentA, committed.AttachmentB };
            for (var i = 0; i < knots.Length; i++)
                Assert.InRange(knots[i].Position.DistanceTo(new(expected[i].X, expected[i].Y, expected[i].Z)), 0f, .001f);
            Assert.True(knots[1].Position.DistanceTo(authoredKnots[1]) > .05f);
            Descendants(scene).OfType<Button>().Single(button => button.Text == "Pause").EmitSignal(BaseButton.SignalName.Pressed);
            Assert.Equal(WorkshopSimulationPhase.Paused, scene.World.WorkshopPhase);
            var part = scene.World.Parts.Single(item => item.AuthoredId == anchor.Id);
            var camera = Assert.Single(Descendants(scene).OfType<Camera3D>());
            using (var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                Position = camera.UnprojectPosition(part.GlobalPosition) }) scene._UnhandledInput(click);
            Assert.Single(Descendants(scene).OfType<Button>(), button => button.Text == "Cut rope");
            await scene.ChangeConnectionAsync(link, false); Frame();
            Assert.Single(Descendants(scene).OfType<Label>(), label => label is { Text: "Cut when the machine goes on", Visible: true });
            Assert.DoesNotContain(Descendants(scene).OfType<Button>(), button => button is { Text: "Cut when the machine goes on" or "Cut rope", Visible: true });
            Assert.Equal(RopeIntegrity.Intact, Assert.Single(scene.World.WorkshopRead.Presentation.Ropes.ToArray()).Integrity);
            Assert.All(retained, node => Assert.True(node.Visible));
            await scene.World.PlaybackWorkshop(WorkshopCommandKind.Step); Frame();
            Assert.Equal(RopeIntegrity.Cut, Assert.Single(scene.World.WorkshopRead.Presentation.Ropes.ToArray()).Integrity);
            Assert.Single(Descendants(scene).OfType<Label>(), label => label is { Text: "Rope cut", Visible: true });
            Assert.DoesNotContain(Descendants(scene).OfType<Button>(), button => button is { Text: "Rope cut" or "Cut rope", Visible: true });
            Assert.All(retained, node => Assert.False(node.Visible));
            await scene.World.ResetWorkshop(); Frame();
            Assert.All(retained, node => Assert.True(node.Visible));
            for (var i = 0; i < knots.Length; i++) Assert.Equal(authoredKnots[i], knots[i].Position);
            for (var i = 0; i < 5; i++) Frame();
            Assert.Equal(retained.Select(node => node.GetInstanceId()), artwork.GetChildren().OfType<MeshInstance3D>().Select(node => node.GetInstanceId()));

            var installed = scene.World.WorkshopRead;
            scene.RefreshConnectionArtwork([]);
            Assert.All(retained, node => Assert.False(node.Visible));
            var fault = Assert.Single(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
            Assert.Equal(WorkshopFaultKind.Fault, fault.Kind);
            Assert.Contains("WireFaultException", fault.ExceptionType, StringComparison.Ordinal);
            Assert.Contains("Missing committed rope observation", fault.Detail, StringComparison.Ordinal);
            Assert.Contains(Descendants(scene).OfType<Label>(), label => label.Text == "Something went wrong, and it was logged. Try again.");
            ExpectWholeFault(scene, "Missing committed rope observation");
            Assert.Equal(installed, scene.World.WorkshopRead);
            scene.RefreshConnectionArtwork(installed.Presentation.Ropes);
            Assert.All(retained, node => Assert.True(node.Visible));
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.All(retained, node => Assert.False(GodotObject.IsInstanceValid(node)));
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    public async Task RopeAuthoringMeasuresSocketsAndRefusesBeforeUndoThenFollowsAChangedMass()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(1), 0, 6, -.18f, 0, 0, 0, 1);
            var weight = WeightTests.Placed(2, 0, 2, 0, 4);
            await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(), new(anchor, weight)));
            var request = new WorkshopConnection(anchor.Id, new PortId("Tie"), weight.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope);
            await scene.ChangeConnectionAsync(request, true);
            var connected = Assert.Single(scene.World.Construction.Connections);
            // Anchor eye is y=6; the four-kilogram load eye is y=2+0.57710344.
            Assert.InRange(connected.RopeLength!.Value, 3.422f, 3.424f);
            var revision = scene.World.Construction.Revision;
            await scene.ChangeConnectionAsync(request with { Target = anchor.Id }, true);
            Assert.Equal(revision, scene.World.Construction.Revision);
            Assert.Equal(connected, Assert.Single(scene.World.Construction.Connections));
            await scene.UndoAsync();
            Assert.Empty(scene.World.Construction.Connections); // Refusal must not insert an Undo entry.
            await scene.ChangeConnectionAsync(request, true);
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(weight.Id, new([new(new("mass"), 8f)])));
            // player-experience.md, "How long a strand is", rule 4: a heavier Weight is larger, so its hook is nearer to the anchor, and the rope
            // stays as short as fits. A rope that kept the length of the lighter Weight would be more than 0.3 m longer.
            var followed = Assert.Single(scene.World.Construction.Connections);
            Assert.True(followed.RopeLength < connected.RopeLength - .3f);
            await scene.ChangeConnectionAsync(connected, false);
            // It is asked for with the length of the lighter Weight. A new rope is measured, so it is as long as the one that followed.
            await scene.ChangeConnectionAsync(connected, true);
            var reconnected = Assert.Single(scene.World.Construction.Connections);
            Assert.InRange(reconnected.RopeLength!.Value - followed.RopeLength!.Value, -.001f, .001f);
            var saved = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(scene.World.Construction, new(3)));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, saved);
            Assert.Equal(reconnected, Assert.Single(loaded.Construction.Connections));
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            await harness.Advance(120);
            Assert.Single(harness.Committed.Presentation.Ropes.ToArray());
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.ResetWorkshop()).Result.Outcome);
            Assert.Equal(reconnected, Assert.Single(scene.World.Construction.Connections));
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DelayedObservationStartupKeepsFramesSafeAndStopsAfterFailureOrRemoval(bool remove)
    {
        var scene = Scene();
        var pending = new TaskCompletionSource();
        var created = false;
        var shown = new List<string>();
        scene.ShowStartupFailure = reason => { shown.Add(reason); return Task.CompletedTask; };
        scene.StartObservation = _ => pending.Task;
        scene.ClientFactory = () => { created = true; throw new InvalidOperationException("Client must not start."); };
        godot.Tree.Root.AddChild(scene);
        var observation = scene.Observation!;
        try
        {
            Assert.False(scene.Startup.IsCompleted);
            scene._Process(0);
            Assert.Empty(scene.World.Registry.Definitions);
            if (remove) { godot.Tree.Root.RemoveChild(scene); pending.SetResult(); }
            else pending.SetException(new InvalidOperationException("external module import failed"));
            await scene.Startup;
            Assert.False(created);
            Assert.NotNull(observation.Terminal);
            Assert.Contains(remove ? "scene removed" : "external module import failed", observation.Terminal.Value.Detail, StringComparison.Ordinal);
            if (!remove) Assert.True(HasLabel(scene, "OBSERVATION UNAVAILABLE"));
            Assert.Equal(remove ? [] : ["external module import failed"], shown);
            if (!remove) ExpectWholeFault(scene, "external module import failed");
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    [Fact]
    public async Task NativePaletteGroupsDeclaredCategoriesAndPreservesTheirDisplayOrder()
    {
        var scene = Scene();
        var discovery = new TaskCompletionSource();
        scene.StartObservation = _ => discovery.Task;
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            Assert.False(scene.Startup.IsCompleted);
            scene._Process(0);
            discovery.SetResult();
            await scene.Startup;
            Assert.Null(scene.Observation!.Terminal);
            var buttons = Descendants(scene).OfType<Button>().Where(button => button.HasMeta("part_kind")).ToArray();
            var first = Assert.Single(buttons, button => button.GetMeta("part_kind").AsString() == "ball");
            var children = first.GetParent().GetChildren();
            var rows = children.Select(node => node is Label label ? label.Text :
                node is Button button ? button.GetMeta("part_kind").AsString() : throw new InvalidOperationException("Unexpected palette row.")).ToArray();
            // S3 (M6): every declared category in ascending value under the heading the player reads, then its discovered packages
            // in declared palette order.
            static string Heading(ElementCategory category) => category switch
            {
                ElementCategory.Motion => "Motion",
                ElementCategory.Goals => "Goals",
                ElementCategory.Power => "Power",
                ElementCategory.Control => "Control",
                ElementCategory.Structure => "Structure",
                _ => throw new ArgumentOutOfRangeException(nameof(category), category, "No palette heading is expected for this category.")
            };
            var expected = TestBundle.Packages.Select(package => package.Declaration.Metadata).GroupBy(metadata => metadata.Category)
                .OrderBy(group => group.Key)
                .SelectMany(group => group.OrderBy(metadata => metadata.PaletteOrder).Select(metadata => metadata.Id).Prepend(Heading(group.Key)))
                .ToArray();
            Assert.Equal(expected, rows);
            var impact = scene.World.Registry.Definitions[new PartId("switch")];
            Assert.Equal("Impact switch", impact.Title);
            Assert.Equal("A qualifying impact sends one activation and closes the independently supplied electrical contact.", impact.Description);
            Assert.Equal(new Color(.94f, .43f, .33f, 1), impact.Color);
            Assert.Equal("res://elements/ImpactSwitch/icon.svg", impact.IconPath);
            var control = Assert.Single(buttons, button => button.GetMeta("part_kind").AsString() == "switch");
            Assert.Contains(Descendants(control).OfType<Label>(), label => label.Text == "Impact switch");
            Assert.Same(WorkshopIcons.Element("res://elements/ImpactSwitch/icon.svg"), control.Icon);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    /// <summary>The page's one defect is in the engine's error log, which a browser shows in its console, with its place and its whole text.</summary>
    private void ExpectWholeFault(Workshop scene, string reason)
    {
        var fault = Assert.Single(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>(), row => row.Kind == WorkshopFaultKind.Fault);
        Assert.Contains(reason, fault.Detail, StringComparison.Ordinal);
        Assert.Contains($"Workshop fault at {fault.Site}: {fault.Detail}", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
    }

    /// <summary>The browser client keeps what a worker tells it in the page's journal. failure: a tick that failed in the worker stops the game
    /// and nobody can read why, or an ordinary refusal stands in the log as a defect.</summary>
    [Fact]
    public async Task ATickThatFailedIsInTheErrorLogAndARefusalIsNot()
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            scene.Diagnostics.Rejection(new InvalidOperationException("an ordinary refusal"));
            Assert.Empty(godot.Errors.Drain());

            scene.Diagnostics.Record(new WorkshopTickFailureDiagnostic(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.GpuAdmission),
                WorkshopRejection.InvalidRead));
            var logged = Assert.Single(godot.Errors.Drain()).ToString();
            Assert.Contains(nameof(WorkshopRejection.InvalidRead), logged, StringComparison.Ordinal);
            Assert.Contains(nameof(WorkshopRejection.GpuAdmission), logged, StringComparison.Ordinal);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    // Defect: a refused start is written only on the canvas, which the page's loading screen covers, so the player waits for ever.
    // Correct: every refused start hands the page the reason once.
    [Theory]
    [InlineData("res://elements/missing-integration-bundle.json", false, "PARTS UNAVAILABLE", "System.IO.InvalidDataException", "missing-integration-bundle.json")]
    [InlineData("res://project.godot", false, "PARTS UNAVAILABLE", "System.IO.InvalidDataException", "malformed")]
    [InlineData(PartRegistry.BundlePath, true, "GPU UNAVAILABLE", "System.InvalidOperationException", "the worker did not start")]
    public async Task ARefusedStartTellsThePlayerWhyAndLeavesNoWorkshop(string path, bool reachesClient, string state, string type, string reason)
    {
        var scene = Scene();
        scene.BundleResourcePath = path;
        var created = false;
        var shown = new List<string>();
        scene.ShowStartupFailure = message => { shown.Add(message); return Task.CompletedTask; };
        scene.ClientFactory = () => { created = true; throw new InvalidOperationException("the worker did not start"); };
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            Assert.Equal(reachesClient, created);
            Assert.Equal(reachesClient ? WorkshopSimulationPhase.Faulted : WorkshopSimulationPhase.Uninitialized, scene.World.WorkshopPhase);
            Assert.Equal(reachesClient, scene.World.Registry.Definitions.Count > 0);
            Assert.True(HasLabel(scene, state));
            Assert.Contains(reason, Assert.Single(shown), StringComparison.Ordinal);
            ExpectWholeFault(scene, reason);
            var observation = Assert.IsAssignableFrom<IWorkshopObservation>(scene.Observation);
            Assert.NotNull(observation.Terminal);
            Assert.Contains(type, observation.Terminal.Value.Detail, StringComparison.Ordinal);
            Assert.Equal(WorkshopObservationRefusal.Retired, observation.Query(observation.Session, WorkshopObservationQuery.Committed).Refusal);
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    // Defect: the page counts the game as started when its workers are ready, so an interface that then cannot be built (an unreadable
    // icon) leaves an empty workshop with no word that it did not start. Correct: the start completes only over a built interface.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheStartCompletesOnlyOnceTheInterfaceIsBuilt(bool interfaceFails)
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var shown = new List<string>();
        var partsAtCompletion = new List<int>();
        scene.ShowStartupFailure = message => { shown.Add(message); return Task.CompletedTask; };
        scene.CompleteStartup = () => { partsAtCompletion.Add(Descendants(scene).Count(node => node.HasMeta("part_kind"))); return Task.CompletedTask; };
        scene.ClientFactory = () =>
        {
            if (interfaceFails) scene.FindChild("PartsScroll", true, false).Free();
            return Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        };
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            if (interfaceFails)
            {
                Assert.Empty(partsAtCompletion);
                Assert.True(HasLabel(scene, "INTERFACE UNAVAILABLE"));
                ExpectWholeFault(scene, Assert.Single(shown));
            }
            else
            {
                Assert.Equal(scene.World.Registry.Definitions.Count, Assert.Single(partsAtCompletion));
                Assert.Empty(shown);
            }
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task RealStartupAndEditorPlaceConfigureWireUndoAndCancelThroughProductionCommands(SimulationCadence cadence)
    {
        var scene = Scene();
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default() with { Simulation = cadence });
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            Assert.NotNull(harness);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.NotEmpty(scene.World.Registry.Definitions);
            async Task Place(PartId part, Vector3 at)
            {
                var composed = RuntimeTestServices.Placement.Compose(scene.World.Registry.Definitions, scene.World.Construction.Instances,
                    new(part, default, false), at, Quaternion.Identity);
                await scene.Ask(_ => scene.PlaceAsync(part, composed));
            }
            await Place(new PartId("powered_gate"), new(0, 3, 0));
            await Place(new PartId("battery"), new(3, 3, 0));
            var instances = scene.World.Construction.Instances;
            Assert.Equal(2, instances.Count);
            var source = Assert.IsType<WorkshopGenericInstance>(instances[1]);
            var changed = source.Parameters.ToDictionary(); changed[new("enabled")] = 0;
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(source.Id, new(changed)));
            Assert.Equal(0, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[1]).Parameters[new("enabled")]);
            await scene.UndoAsync();
            Assert.Equal(1, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[1]).Parameters[new("enabled")]);
            var link = new WorkshopConnection(source.Id, new PortId("Supply"), instances[0].Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
            await scene.ChangeConnectionAsync(link, true);
            Assert.Single(scene.World.Construction.Connections);
            await scene.ChangeConnectionAsync(link, false);
            Assert.Empty(scene.World.Construction.Connections);
            await scene.UndoAsync();
            Assert.Single(scene.World.Construction.Connections);
            var before = scene.World.Construction;
            await scene.Ask(_ => scene.PlaceAsync(new PartId("ball"), new(new(8, 2, 0), Quaternion.Identity, null, PlacementRefusal.OutsideBench)));
            Assert.Equal(before.Revision, scene.World.Construction.Revision);
            Assert.Equal(before.Instances.Count, scene.World.Construction.Instances.Count);
            scene.CancelTool();
            Assert.True(HasLabel(scene, "Choose a part to place it, or a tool at the top to connect parts."));
            await scene.UndoAsync();
            Assert.Empty(scene.World.Construction.Connections);
            await Place(new PartId("clock"), new(-3, 3, 0));
            var clock = Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[2]);
            Assert.Equal(new GpuBodyId(3), clock.Id);
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(clock.Id, new([new(new("interval_seconds"), -1)])));
            Assert.Equal(.1f, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[2]).Parameters[new("interval_seconds")]);
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(clock.Id, new([new(new("interval_seconds"), 13)])));
            Assert.Equal(12f, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[2]).Parameters[new("interval_seconds")]);
            var valid = scene.World.Construction;
            await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(clock.Id, new([new(new("interval_seconds"), float.NaN)])));
            await scene.ChangeConnectionAsync(link with { Target = new(999) }, true);
            Assert.True(HasLabel(scene, "That cannot be connected."));
            Assert.Equal(valid.Revision, scene.World.Construction.Revision);
            Assert.Equal(valid.Instances, scene.World.Construction.Instances);
            Assert.Empty(scene.World.Construction.Connections);
            await scene.UndoAsync();
            Assert.Equal(.1f, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[2]).Parameters[new("interval_seconds")]);
            foreach (var wired in new[] { false, true })
            {
                if (wired) await scene.ChangeConnectionAsync(link, true);
                Assert.Equal(wired ? 1 : 0, scene.World.Construction.Connections.Count);
                var run = await scene.World.RunWorkshop();
                Assert.True(run.Applicable);
                Assert.Equal(WorkshopCommandOutcome.Applied, run.Result.Outcome);
                await harness.Advance(2 * (int)harness.Construction.Settings.SimulationRate.Numerator);
                var blade = Assert.Single(harness.Committed.Presentation.Actuators.ToArray(), actuator => actuator.Owner == instances[0].Id);
                if (wired) Assert.True(blade.Coordinate > 1.3f, "The authored supplied gate clears the opening.");
                else Assert.True(blade.Coordinate < .2f, "Removing only the supply wire leaves the authored gate closed.");
                Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.ResetWorkshop()).Result.Outcome);
            }
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
    }
}
