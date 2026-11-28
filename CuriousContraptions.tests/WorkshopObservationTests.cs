using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Mechanical;
using System.Buffers.Binary;
using System.Collections.Immutable;
using CuriousContraptions.Simulation;
using W = CuriousContraptions.Wire;
using Google.FlatBuffers;

namespace CuriousContraptions.Tests;

public sealed class WorkshopObservationTests
{

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task LateCaptureResolvesItsOriginalAuthoredSceneAfterCadenceAndLaterEdits(bool delayRunAcknowledgement, bool earlyMalformed)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        var original = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2),
            WorkshopCadenceSettings.Default(), new(1), new(.45f));
        await transport.Construct(original);
        var first = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var scene = transport.InstalledScene.Identity;
        transport.HoldNextAcknowledgement = delayRunAcknowledgement;
        if (earlyMalformed)
        {
            transport.HoldAnimationPrepared = true;
            transport.HoldInjectedAcknowledgement();
        }
        var run = client.Execute(WorkshopCommandKind.Run);
        if (earlyMalformed)
        {
            var owner = client.Pending!.Value;
            var owed = transport.TakeAnimationPrepared();
            transport.InjectAcknowledgement(first with { Sequence = new(owner.Sequence.Value + 10), Scene = null });
            var timeout = TimeSpan.FromSeconds(5);
            var cancellation = TestContext.Current.CancellationToken;
            await Assert.ThrowsAsync<ArgumentException>(() => run.WaitAsync(timeout, cancellation));
            Assert.Equal(owner, client.Pending);
            transport.HoldAnimationPrepared = false;
            owed();
            Assert.Equal(WorkshopCommandOutcome.Applied,
                (await transport.InjectedDispatch.WaitAsync(timeout, cancellation)).Result.Outcome);
            Assert.Null(client.Pending);
        }
        else if (delayRunAcknowledgement) Assert.False(run.IsCompleted);
        else Assert.Equal(WorkshopCommandOutcome.Applied, (await run).Response.Result.Outcome);
        await client.Execute(WorkshopCommandKind.Reset);
        var changedSettings = original.Settings with { Simulation = SimulationCadence.Hz240 };
        Assert.Equal(WorkshopCommandOutcome.Applied,
            (await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: changedSettings)).Response.Result.Outcome);
        var cadenceSource = port.Authored(port.Session, transport.InstalledScene.Identity);
        Assert.Equal(original with { Settings = changedSettings }, cadenceSource.Value.Construction);
        await transport.Construct(new(new(3), changedSettings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(9), 3, 7, 0, 0, 0, 0, 1))));
        if (delayRunAcknowledgement) transport.ReleaseAcknowledgement();
        if (!earlyMalformed) Assert.Equal(WorkshopCommandOutcome.Applied, (await run).Response.Result.Outcome);
        var profile = new WorkshopGpuProfile(original.Settings.Simulation, original.Settings.Physical, first.Cadence);
        var trace = new WorkshopTrace();
        trace.Begin(port.Session, CompiledSceneFixture.Compile(original, scene), first.Read.Epoch, first.Projection, profile);
        trace.Append(WorkshopTraceRecord.Encode(new(first.Read.Epoch, first.Read.Tick, first.Read.Bodies, first.Read.Captures), profile)); trace.FinishCapture(TraceEnd.Reset);
        trace.Flush(WorkshopSimulationPhase.Building);
        transport.DeliverObservation(WorkshopWireFlatBuffers.EncodeObservations(new(port.Session,
            WorkshopRuntimeRole.Simulation, trace.Diagnostics.Snapshot().ToImmutableArray())));
        var capture = port.Diagnostics(port.Session, default).Value!.Select(row => row.Record)
            .OfType<WorkshopCaptureDiagnostic>().First(row => row.Stage == WorkshopCaptureStage.Begin);
        Assert.Equal(scene, capture.Scene);
        var source = port.Authored(capture.Session, capture.Scene!.Value);
        Assert.Equal(WorkshopObservationRefusal.None, source.Refusal);
        Assert.Equal(original, source.Value.Construction);
        using var projected = WorkshopObservationProjection.Diagnostic<ExternalObject>(RuntimeTestServices.Core.Presentation, capture, source.Value);
        var authored = Assert.IsType<ExternalObject>(projected.Fields["construction"]);
        Assert.Equal("first_principles", Assert.IsType<ExternalObject>(authored.Fields["puzzle"]).Fields["id"]);
        Assert.Equal((int)original.Settings.Simulation, authored.Fields["simulation"]);
        Assert.Equal(original.Instances.Count, Assert.IsType<ExternalObject>(authored.Fields["instances"]).Items.Count);
        Assert.Null(port.Terminal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrForeignCaptureAssociationRetiresOnlyObservation(bool foreignSession)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        var original = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1)));
        await transport.Construct(original);
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var trace = new WorkshopTrace();
        var profile = new WorkshopGpuProfile(original.Settings.Simulation, original.Settings.Physical, before.Cadence);
        trace.Begin(foreignSession ? new(777, 888) : port.Session,
            CompiledSceneFixture.Compile(original, new(999)), before.Read.Epoch, before.Projection, profile);
        trace.Append(WorkshopTraceRecord.Encode(new(before.Read.Epoch, before.Read.Tick, before.Read.Bodies, before.Read.Captures), profile)); trace.FinishCapture(TraceEnd.Reset);
        trace.Flush(WorkshopSimulationPhase.Building);
        transport.DeliverObservation(WorkshopWireFlatBuffers.EncodeObservations(new(port.Session,
            WorkshopRuntimeRole.Simulation, trace.Diagnostics.Snapshot().ToImmutableArray())));
        _ = port.Diagnostics(port.Session, default);
        Assert.NotNull(port.Terminal);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
    }

    [Theory]
    [InlineData(WorkshopCommandOutcome.Rejected)]
    [InlineData(WorkshopCommandOutcome.Cancelled)]
    [InlineData(WorkshopCommandOutcome.Superseded)]
    public async Task ObservationOwnerReleasesTerminalUnusedCandidates(WorkshopCommandOutcome outcome)
    {
        await using var world = await WorkshopIntegrationHarness.Building(new(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1))));
        var session = world.Latest.Session;
        var observation = new WorkshopObservation(RuntimeTestServices.Core, session, new WorkshopDiagnostics());
        var active = new WorkshopCommand(new(90), WorkshopCommandKind.Construct, new(1), new(1),
            CompiledSceneFixture.Compile(world.Construction, new(90)), Session: session);
        observation.Associate(active, world.Construction);
        observation.Install(world.Latest with { Scene = active.Scene }, active.Scene!.Identity, ScheduleTransition.Configure);
        observation.CompleteCandidate(active);
        var candidate = active with { Sequence = new(91), Scene = CompiledSceneFixture.Compile(world.Construction with { Revision = new(3) }, new(91)) };
        observation.Associate(candidate, world.Construction with { Revision = new(3) });
        var pending = observation.Authored(session, candidate.Scene!.Identity);
        Assert.Equal(WorkshopObservationRefusal.None, pending.Refusal);
        Assert.Null(pending.Value.Command.Scene); // Associations retain metadata, never the compiled graph.
        observation.Receipt(candidate, world.Latest with { Result = new(outcome, WorkshopRejection.InvalidConstruction) }, false);
        observation.CompleteCandidate(candidate);
        Assert.Equal(WorkshopObservationRefusal.None, observation.Authored(session, active.Scene!.Identity).Refusal);
        Assert.Equal(WorkshopObservationRefusal.NotCommitted, observation.Authored(session, candidate.Scene.Identity).Refusal);
        Assert.NotNull(observation.Terminal);
        Assert.Equal(WorkshopObservationRefusal.Retired, observation.Authored(session, active.Scene.Identity).Refusal);
    }


    [Theory]
    [InlineData(WorkshopCommandOutcome.Rejected)]
    [InlineData(WorkshopCommandOutcome.Cancelled)]
    [InlineData(WorkshopCommandOutcome.Superseded)]
    public async Task UnsuccessfulRunReleasesOnlyItsPendingSceneOwnership(WorkshopCommandOutcome outcome)
    {
        await using var world = await WorkshopIntegrationHarness.Building(new(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1))));
        var session = world.Latest.Session;
        var observation = new WorkshopObservation(RuntimeTestServices.Core, session, new WorkshopDiagnostics());
        var first = new WorkshopCommand(new(90), WorkshopCommandKind.Construct, new(1), new(1),
            CompiledSceneFixture.Compile(world.Construction, new(90)), Session: session);
        observation.Associate(first, world.Construction);
        observation.Install(world.Latest with { Scene = first.Scene }, first.Scene!.Identity, ScheduleTransition.Configure);
        observation.CompleteCandidate(first);
        var run = first with { Sequence = new(91), Kind = WorkshopCommandKind.Run, Scene = null };
        observation.BeginRun(run);
        var replacement = first with { Sequence = new(92), Scene = CompiledSceneFixture.Compile(world.Construction, new(92)) };
        observation.Associate(replacement, world.Construction);
        observation.Install(world.Latest with { Scene = replacement.Scene }, replacement.Scene!.Identity, ScheduleTransition.Configure);
        observation.CompleteCandidate(replacement);
        Assert.Equal(WorkshopObservationRefusal.None, observation.Authored(session, first.Scene!.Identity).Refusal);
        observation.Receipt(run, world.Latest with { Result = new(outcome, WorkshopRejection.InvalidConstruction) }, false);
        observation.CompleteCandidate(run);
        Assert.Equal(WorkshopObservationRefusal.None, observation.Authored(session, replacement.Scene!.Identity).Refusal);
        Assert.Equal(WorkshopObservationRefusal.NotCommitted, observation.Authored(session, first.Scene.Identity).Refusal);
    }

    [Fact]
    public async Task SupersededUncapturedEditsReleaseTheirSourcesWhileCurrentSceneRemainsUsable()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var port = client.Observation;
        var source = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1)));
        await transport.Construct(source);
        var obsolete = transport.InstalledScene.Identity;
        for (ulong revision = 3; revision < 13; revision++)
            await transport.Construct(source with { Revision = new(revision) });
        var active = transport.InstalledScene.Identity;
        Assert.Equal(WorkshopObservationRefusal.None, port.Authored(port.Session, active).Refusal);
        Assert.Equal(WorkshopObservationRefusal.NotCommitted, port.Authored(port.Session, obsolete).Refusal);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        await transport.Advance(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
    }
    public enum StartupFailure { None, Bootstrap, Qualification, Initialize }
    [Fact]
    public async Task QueriesFollowCommittedRunPauseStepAndResetWithoutConsumingTheUi()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        var construction = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2),
            WorkshopCadenceSettings.Default(), new(1), new(1f));
        await transport.Construct(construction);
        var built = port.Query(port.Session, WorkshopObservationQuery.Committed);
        Assert.Equal(WorkshopObservationRefusal.None, built.Refusal);
        Assert.Equal(WorkshopSimulationPhase.Building, built.Value.Phase);
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(3);
        var running = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        Assert.Equal(WorkshopSimulationPhase.Running, running.Phase);
        Assert.True(running.Read.Tick.Value > 0);
        Assert.True(client.TryRead(out var delivered));
        Assert.Equal(running.Read.Tick, delivered.Read.Tick);
        await client.Execute(WorkshopCommandKind.Pause);
        Assert.Equal(WorkshopSimulationPhase.Paused, port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Phase);
        var step = await client.Execute(WorkshopCommandKind.Step);
        Assert.Equal(step.Response.Read.Tick, port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read.Tick);
        await client.Execute(WorkshopCommandKind.Reset);
        var reset = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        Assert.Equal(0ul, reset.Read.Tick.Value);
        Assert.Equal(built.Value.Read.Bodies.Count, reset.Read.Bodies.Count);
        for (var i = 0; i < reset.Read.Bodies.Count; i++)
        {
            Assert.Equal(built.Value.Read.Bodies[i].Body.Local, reset.Read.Bodies[i].Body.Local);
            Assert.Equal(built.Value.Read.Bodies[i].Rotation, reset.Read.Bodies[i].Rotation);
        }
        Assert.True(running.Read.Tick.Value > 0); // Retained observations do not turn into Reset state.
        var receipts = port.Receipts(port.Session, default).Value!;
        Assert.Contains(receipts, receipt => receipt.Kind == WorkshopCommandKind.Run && receipt.Result.Outcome == WorkshopCommandOutcome.Applied);
        Assert.Equal(WorkshopCommandKind.Reset, receipts[^1].Kind);
        Assert.Equal(port.Session, receipts[^1].Session);
        var saved = await client.Execute(WorkshopCommandKind.Save);
        Assert.Equal(WorkshopCommandOutcome.Applied, saved.Response.Result.Outcome);
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(1000))));
        await transport.Construct(loaded.Construction);
        var restored = port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read;
        Assert.Equal(reset.Read.Bodies.Count, restored.Bodies.Count);
        for (var i = 0; i < restored.Bodies.Count; i++)
        {
            Assert.Equal(reset.Read.Bodies[i].Body.Id, restored.Bodies[i].Body.Id);
            Assert.Equal(reset.Read.Bodies[i].Body.Local, restored.Bodies[i].Body.Local);
            Assert.Equal(reset.Read.Bodies[i].Rotation, restored.Bodies[i].Rotation);
        }
        Assert.Contains(port.Receipts(port.Session, receipts[^1].Ordinal).Value!, receipt =>
            receipt.Kind == WorkshopCommandKind.Save && receipt.Result.Outcome == WorkshopCommandOutcome.Applied);
    }

    [Fact]
    public async Task RejectedCommandsPreserveTheQueryAndReceiptGrowthPreservesEveryCompletion()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        for (var i = 0; i < 70; i++)
        {
            var delivery = await transport.Client.Execute(WorkshopCommandKind.Resume);
            Assert.Equal(WorkshopCommandOutcome.Rejected, delivery.Response.Result.Outcome);
        }
        var receipts = port.Receipts(port.Session, default).Value!;
        Assert.Equal(71, receipts.Length); // Initialize, then seventy refused controls.
        Assert.Equal(WorkshopCommandKind.Initialize, receipts[0].Kind);
        Assert.All(receipts.Skip(1), receipt => Assert.Equal(WorkshopCommandKind.Resume, receipt.Kind));
        Assert.Equal(1ul, receipts[0].Ordinal.Value);
        Assert.Equal(71ul, receipts[^1].Ordinal.Value);
        Assert.Empty(port.Receipts(port.Session, receipts[^1].Ordinal).Value!);
        receipts[0] = default;
        Assert.Equal(WorkshopCommandKind.Initialize, port.Receipts(port.Session, default).Value![0].Kind);
        var after = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        Assert.Equal(before.Read.Epoch, after.Read.Epoch);
        Assert.Equal(before.Read.Revision, after.Read.Revision);
        Assert.Equal(before.Read.Tick, after.Read.Tick);
    }

    [Fact]
    public async Task ADelayedLowerSequenceRemainsVisibleAfterTheLaterReceiptWasRead()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var initial = port.Receipts(port.Session, default).Value![^1].Ordinal;
        transport.HoldNextAcknowledgement = true;
        var earlier = transport.Client.Execute(WorkshopCommandKind.Save);
        Assert.False(earlier.IsCompleted);
        await transport.Client.Execute(WorkshopCommandKind.Resume);
        var first = Assert.Single(port.Receipts(port.Session, initial).Value!);
        Assert.Equal(WorkshopCommandKind.Resume, first.Kind);
        transport.ReleaseAcknowledgement();
        await earlier;
        var late = Assert.Single(port.Receipts(port.Session, first.Ordinal).Value!);
        Assert.Equal(WorkshopCommandKind.Save, late.Kind);
        Assert.True(late.Sequence.Value < first.Sequence.Value);
        Assert.True(late.Ordinal.Value > first.Ordinal.Value);
        Assert.Empty(port.Receipts(port.Session, late.Ordinal).Value!);
    }

    public enum BadAcknowledgement { ForeignSequence, ReadInstead, Truncated, MemoryCarriage }

    [Theory]
    [InlineData(BadAcknowledgement.ForeignSequence)]
    [InlineData(BadAcknowledgement.ReadInstead)]
    [InlineData(BadAcknowledgement.Truncated)]
    [InlineData(BadAcknowledgement.MemoryCarriage)]
    public async Task MalformedAcknowledgementRetainsOnlyItsOwnLease(BadAcknowledgement bad)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        if (bad == BadAcknowledgement.MemoryCarriage)
        {
            await client.Execute(WorkshopCommandKind.Run);
            await client.Execute(WorkshopCommandKind.Pause);
            Assert.True((await client.Execute(WorkshopCommandKind.Resume)).Applicable);
            await client.Execute(WorkshopCommandKind.Pause);
        }
        var initial = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => bad switch
        {
            BadAcknowledgement.ForeignSequence => Encode(response with { Sequence = new(response.Sequence.Value + 1) }),
            BadAcknowledgement.ReadInstead => Encode(AsRead(response)),
            BadAcknowledgement.Truncated => Encode(response)[..^1],
            BadAcknowledgement.MemoryCarriage => AppendMemoryToAppliedResume(response),
            _ => throw new ArgumentOutOfRangeException(nameof(bad))
        };
        transport.HoldNextAcknowledgement = true;
        var malformed = client.Execute(WorkshopCommandKind.Resume);
        transport.HoldNextDispatch = true;
        var valid = client.Execute(WorkshopCommandKind.Reset);
        transport.ReleaseAcknowledgement();
        if (bad == BadAcknowledgement.Truncated)
            Assert.Equal(WireFaultReason.Truncated, (await Assert.ThrowsAsync<WireFaultException>(() => malformed)).Reason);
        else
            await Assert.ThrowsAsync<ArgumentException>(() => malformed);
        Assert.Equal(new CommandSequence(initial.Sequence.Value + 2), client.Pending!.Value.Sequence);
        Assert.Empty(client.Observation.Receipts(client.Observation.Session, initial.Ordinal).Value!);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseDispatch();
        var reset = await valid;
        Assert.Equal(new CommandSequence(initial.Sequence.Value + 2), reset.Response.Sequence);
        Assert.Equal(WorkshopCommandOutcome.Applied, reset.Response.Result.Outcome);
        var reused = await client.Execute(WorkshopCommandKind.Resume);
        Assert.Equal(new CommandSequence(reset.Response.Sequence.Value + 1), reused.Response.Sequence);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), reused.Response.Result);
        Assert.Equal(new[] { reset.Response.Sequence, reused.Response.Sequence },
            client.Observation.Receipts(client.Observation.Session, initial.Ordinal).Value!.Select(receipt => receipt.Sequence));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConstructionAcknowledgementRequiresItsMatchingScheduleCommit(bool otherCommit)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var initial = ReceiptAfter(client);
        var incumbent = Committed(client);
        var candidate = Scene(new(2), new(17));
        Task<WorkshopDelivery>? reset = null;
        if (otherCommit)
        {
            transport.HoldPreparation = true;
            reset = client.Execute(WorkshopCommandKind.Reset);
            transport.HoldNextDispatch = true;
        }
        transport.TransformNextAcknowledgement = response => Encode(response with
        {
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None)
        });
        // The worker returns an incumbent read on both WrongRevision and StaleGeneration.
        var forged = client.Execute(WorkshopCommandKind.Construct, otherCommit ? candidate : candidate with { Revision = new(3) });
        if (reset is not null)
        {
            transport.HoldPreparation = false;
            transport.CompletePreparation();
            Assert.True((await reset).Applicable);
            incumbent = Committed(client);
            initial = ReceiptAfter(client);
            transport.ReleaseDispatch();
        }
        await Assert.ThrowsAsync<ArgumentException>(() => forged);
        Assert.Equal(incumbent.Read.Bodies.Count, Committed(client).Read.Bodies.Count);
        Assert.Equal(incumbent.Read.Epoch, client.Epoch);
        Assert.Equal(initial, ReceiptAfter(client));

        var installed = await transport.Construct(candidate);
        Assert.True(installed.Applicable);
        Assert.Equal(transport.InstalledScene.Identity, client.Observation.Authored(client.Observation.Session, transport.InstalledScene.Identity).Value.Scene);
        Assert.Equal(candidate, client.Observation.Authored(client.Observation.Session, transport.InstalledScene.Identity).Value.Construction);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedConfigurePrepareRequiresTheInstalledBuildingPredecessor(bool paused)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        if (paused) Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var incumbent = Committed(client);
        var settings = transport.Schedule.Settings with { Simulation = SimulationCadence.Hz60 };
        var receipts = transport.BrowserReceiptAttempts;
        transport.HoldNextDispatch = true;
        transport.RewriteNextDispatch = command =>
        {
            Assert.Equal(client.Pending!.Value.Sequence, command.Sequence);
            var candidate = incumbent with
            {
                Sequence = command.Sequence, Scene = command.Scene, Phase = WorkshopSimulationPhase.Building,
                Cadence = new(incumbent.Cadence.Value + 1), Projection = new(incumbent.Projection.Value + 1),
                Read = incumbent.Read with { Revision = new(incumbent.Read.Revision.Value + 1) }
            };
            RuntimeTestServices.Core.Presentation.ValidateAuthoredRead(candidate.Read, command.Scene!, client.Epoch);
            Assert.Equal("Configure requires an installed Building predecessor.",
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(candidate, ScheduleTransition.Configure)).Message);
            Assert.Equal(receipts, transport.BrowserReceiptAttempts);
            Assert.Equal(incumbent.Projection, Committed(client).Projection);
            return command;
        };
        var pending = client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        Assert.False(pending.IsCompleted);
        transport.ReleaseDispatch();
        var rejected = await pending;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), rejected.Response.Result);
        Assert.Equal(incumbent.Phase, rejected.Response.Phase);
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        var actual = await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        Assert.True(actual.Applicable);
        Assert.Equal(settings, transport.Schedule.Settings);
        Assert.Contains(transport.ScheduleReceipts, receipt => receipt.Kind == ScheduleControlKind.Prepared &&
            receipt.Projection == actual.Response.Projection);
    }

    [Fact]
    public async Task HeldConstructFaultPrecedesAnOtherwiseAdmissibleBuildingConfigure()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var earlierReceipt = ReceiptAfter(client);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrived;
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
        var fault = client.Execute(WorkshopCommandKind.Construct, Scene(new(2), new(18)));
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(fault.IsCompleted);
        Assert.Equal(WorkshopSimulationPhase.Building, Committed(client).Phase);
        Assert.Equal(earlierReceipt, ReceiptAfter(client));

        var settings = transport.Schedule.Settings with { Simulation = SimulationCadence.Hz60 };
        var receipts = transport.BrowserReceiptAttempts;
        transport.RewriteNextDispatch = command =>
        {
            var endpoint = incumbent with
            {
                Sequence = command.Sequence, Scene = command.Scene,
                Cadence = new(incumbent.Cadence.Value + 1), Projection = new(incumbent.Projection.Value + 1),
                Read = incumbent.Read with { Revision = new(incumbent.Read.Revision.Value + 1) }
            };
            RuntimeTestServices.Core.Presentation.ValidateAuthoredRead(endpoint.Read, command.Scene!, client.Epoch);
            Assert.Equal("Configure requires an installed Building predecessor.",
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(endpoint, ScheduleTransition.Configure)).Message);
            return command;
        };
        var refused = await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), refused.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, refused.Response.Phase);
        Assert.Equal(receipts, transport.BrowserReceiptAttempts);
        Assert.Equal(incumbent.Projection, Committed(client).Projection);
        transport.ReleaseAcknowledgement();
        var actualFault = await fault;
        Assert.True(actualFault.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), actualFault.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings)).Applicable);
        Assert.Equal(settings, transport.Schedule.Settings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InitializeCanReportItsActualFaultBeforeAnySeedIsInstalled(bool unownedDrive)
    {
        WorkshopResponse? formed = null;
        var journal = new WorkshopDiagnostics();
        WorkshopActivationAnimationTests.NativeClient? transport = null;
        void Start() => _ = new WorkshopActivationAnimationTests.NativeClient(diagnostics: journal, configureTransport: native =>
        {
            transport = native;
            native.OnTerminal = response => formed = response;
            native.CorruptNextPhysicalCandidate = bytes =>
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
            if (unownedDrive) native.TransformNextAcknowledgement = UninstalledDriveAcknowledgement;
        });
        if (unownedDrive)
        {
            Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(Start).Reason);
            Assert.Empty(transport!.CompletedAcknowledgements);
        }
        else
        {
            Assert.Equal("The WebGPU simulation worker could not initialize.", Assert.Throws<InvalidOperationException>(Start).Message);
            Assert.Equal(Assert.IsType<WorkshopResponse>(formed).Sequence, Assert.Single(transport!.CompletedAcknowledgements));
        }
        var response = Assert.IsType<WorkshopResponse>(formed);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, response.Phase);
        Assert.Equal(default, response.Read.Epoch);
        Assert.Null(response.Scene);
        var drive = new PhysicsDriveTargetRead([new(new(1), new(2), 0f)]);
        Assert.Throws<ArgumentException>(() => Encode(response with { Read = response.Read with { DriveTargets = drive } }));
    }

    private static byte[] UninstalledDriveAcknowledgement(WorkshopResponse actual)
    {
        var builder = new FlatBufferBuilder(256);
        W.WorkshopResponse.StartDriveTargetsVector(builder, 1);
        W.RevoluteDriveTargetRecord.CreateRevoluteDriveTargetRecord(builder, 1, 2, 0f);
        var drive = builder.EndVector();
        var identity = new byte[16];
        actual.Session.WriteTo(identity);
        var session = W.WorkshopResponse.CreateSessionVector(builder, identity);
        W.WorkshopResponse.StartWorkshopResponse(builder);
        W.WorkshopResponse.AddSequence(builder, actual.Sequence.Value);
        W.WorkshopResponse.AddKind(builder, (W.ResponseKind)actual.Kind);
        W.WorkshopResponse.AddOutcome(builder, (W.CommandOutcome)actual.Result.Outcome);
        W.WorkshopResponse.AddReason(builder, (byte)actual.Result.Reason);
        W.WorkshopResponse.AddPhase(builder, (W.SimulationPhase)actual.Phase);
        W.WorkshopResponse.AddEpoch(builder, actual.Read.Epoch.Value);
        W.WorkshopResponse.AddTick(builder, actual.Read.Tick.Value);
        W.WorkshopResponse.AddRevision(builder, actual.Read.Revision.Value);
        W.WorkshopResponse.AddPhysicalCommit(builder,
            W.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, actual.Read.PhysicalRevision.Value));
        W.WorkshopResponse.AddSession(builder, session);
        W.WorkshopResponse.AddDriveTargets(builder, drive);
        var root = W.WorkshopResponse.EndWorkshopResponse(builder);
        builder.FinishSizePrefixed(root.Value, WorkshopWireFlatBuffers.FileIdentifier(W.WireRootIdentifier.WorkshopResponse));
        return builder.SizedByteArray();
    }

    [Fact]
    public async Task StepAtTheRunLimitCannotHaveProducedAnInvalidReadFault()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = transport.Schedule.Settings with { Simulation = SimulationCadence.Hz60 };
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(checked((int)settings.RunTickLimit));
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var ordinary = await client.Execute(WorkshopCommandKind.Step);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), ordinary.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Paused, ordinary.Response.Phase);

        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(ordinary.Response.Result, actual.Result);
            return Encode(actual with { Phase = WorkshopSimulationPhase.Faulted,
                Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead) });
        };
        var fault = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Step));
        Assert.Equal("Faulted acknowledgement cannot be produced by this command.", fault.Message);
        Assert.Equal(ordinary.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(WorkshopSimulationPhase.Paused, Committed(client).Phase);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
    }

    [Fact]
    public async Task PlaybackOperationExhaustionKeepsItsRunningPhaseAndReadOrder()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient(initialOperation: new(ulong.MaxValue - 2));
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        bool? barrier = null;
        transport.TerminalReservation = (_, _, _, waits) => barrier = waits;
        var pause = await client.Execute(WorkshopCommandKind.Pause);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), pause.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Running, pause.Response.Phase);
        Assert.False(barrier);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        Assert.Equal(pause.Response.Sequence, ReceiptAfter(client).Sequence);
    }

    [Theory]
    [InlineData(WorkshopCommandKind.Initialize, false)]
    [InlineData(WorkshopCommandKind.Save, false)]
    [InlineData(WorkshopCommandKind.Dispose, false)]
    [InlineData(WorkshopCommandKind.Run, false)]
    [InlineData(WorkshopCommandKind.Pause, false)]
    [InlineData(WorkshopCommandKind.Resume, false)]
    [InlineData(WorkshopCommandKind.ConfigureCadence, true)]
    [InlineData(WorkshopCommandKind.Construct, true)]
    [InlineData(WorkshopCommandKind.Reset, true)]
    [InlineData(WorkshopCommandKind.Step, true)]
    [InlineData(WorkshopCommandKind.Cancel, false)]
    public void ExhaustedAuthorityHasOnlyItsActualTypedFaultOrigins(WorkshopCommandKind kind, bool canFault)
    {
        Assert.False(WorkshopCommandResultRules.CanFaultCommand(kind, WorkshopRejection.IdentityExhausted,
            new(ulong.MaxValue - 1), WorkshopSimulationPhase.Building));
        Assert.Equal(canFault, WorkshopCommandResultRules.CanFaultCommand(kind, WorkshopRejection.IdentityExhausted,
            new(ulong.MaxValue), WorkshopSimulationPhase.Building));
        Assert.False(WorkshopCommandResultRules.CanFaultCommand(kind, WorkshopRejection.InvalidRead,
            new(ulong.MaxValue), kind == WorkshopCommandKind.Step ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Building));
    }

    [Fact]
    public void AuthorityExhaustionRespectsTheProducersEarlierPhaseCheck()
    {
        var max = new AuthorityRevision(ulong.MaxValue);
        var save = WorkshopSimulation.StageRevisionCommand(WorkshopCommandKind.Save, WorkshopSimulationPhase.Building, max,
            busy: false, operationAvailable: true, out var saveFault, out _);
        var projected = Assert.IsType<WorkshopSimulation.AuthorityFault>(saveFault);
        Assert.Equal(WorkshopSimulationPhase.Faulted, projected.Phase);
        Assert.Equal(WorkshopRejection.IdentityExhausted, projected.Reason);
        Assert.Equal(WorkshopCommandEffect.AuthorityExhausted, save!.Value.Effect);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), save.Value.Result);
        var busySave = WorkshopSimulation.StageRevisionCommand(WorkshopCommandKind.Save, WorkshopSimulationPhase.Building, max,
            busy: true, operationAvailable: true, out var busyFault, out _);
        Assert.Null(busyFault);
        Assert.Equal(WorkshopCommandEffect.None, busySave!.Value.Effect);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busySave.Value.Result);
        Assert.False(WorkshopCommandResultRules.CanFaultCommand(WorkshopCommandKind.ConfigureCadence,
            WorkshopRejection.IdentityExhausted, max, WorkshopSimulationPhase.Paused));
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted),
            WorkshopSimulationPhase.Faulted, default(WorkshopRead) with { Revision = max });
        Assert.True(WorkshopAcknowledgementOrder.ForReceipt(WorkshopCommandKind.Save, response, WorkshopSimulationPhase.Building).EntersFault);
        Assert.False(WorkshopAcknowledgementOrder.ForReceipt(WorkshopCommandKind.Save, response, WorkshopSimulationPhase.Running).EntersFault);
        Assert.False(WorkshopAcknowledgementOrder.ForReceipt(WorkshopCommandKind.Save,
            response with { Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy) }, WorkshopSimulationPhase.Building).EntersFault);
    }

    [Fact]
    public async Task ImpossibleSaveFaultRefusesWithoutPublishingOrCompletingItsOwnLease()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var prior = ReceiptAfter(client);
        transport.RewriteNextDispatch = command => command with { Revision = new(command.Revision.Value + 1) };
        transport.TransformNextAcknowledgement = response =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), response.Result);
            Assert.Equal(incumbent.Read.Revision, response.Read.Revision);
            return Encode(response with { Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.Busy), Phase = WorkshopSimulationPhase.Faulted });
        };
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Save));
        Assert.Equal("Faulted acknowledgement cannot be produced by this command.", refused.Message);
        var exact = transport.ProducedAcknowledgements[^1];
        Assert.DoesNotContain(exact, transport.CompletedAcknowledgements);
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.Equal(incumbent.Phase, Committed(client).Phase);
        Assert.True((await client.Execute(WorkshopCommandKind.Save)).Applicable);
    }

    public enum FaultWitnessCase { Undelivered, Older, Restamped }

    [Theory]
    [InlineData(FaultWitnessCase.Undelivered)]
    [InlineData(FaultWitnessCase.Older)]
    [InlineData(FaultWitnessCase.Restamped)]
    public async Task FaultNeedsTheLatestDeliveredPhysicalWitnessRatherThanAnAcknowledgement(FaultWitnessCase witness)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var earlier = transport.LatestWorkerRead;
        await transport.AdvanceWithoutDelivery();
        var queued = transport.LatestWorkerRead;
        var phaseOnly = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(queued.Read.Tick, phaseOnly.Response.Read.Tick);
        Assert.Equal(WorkshopSimulationPhase.Running, phaseOnly.Response.Phase);
        if (witness == FaultWitnessCase.Older) transport.DeliverRead(queued);
        var prior = ReceiptAfter(client);
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), actual.Result);
            Assert.Equal(queued.Read.Tick, actual.Read.Tick);
            var capture = earlier.Read.Capture!.Value;
            return Encode(witness switch
            {
                FaultWitnessCase.Older => actual with { Read = earlier.Read, SourcePulse = earlier.SourcePulse },
                FaultWitnessCase.Restamped => actual with { SourcePulse = earlier.SourcePulse,
                    Read = earlier.Read with { Capture = capture with { Time = new(capture.Time.Value + 1) } } },
                _ => actual
            });
        };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Reset));
        Assert.Equal("Faulted acknowledgement must name its witnessed physical endpoint.", error.Message);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        if (witness != FaultWitnessCase.Older)
        {
            transport.DeliverRead(queued);
            Assert.Equal(queued.Publication, Committed(client).Publication);
        }
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NonInstallingAppliedMustOwnItsOriginalRoute(bool forged)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var memory = (await client.Execute(WorkshopCommandKind.ObserveMemory)).Response.Memory;
        Assert.NotNull(memory);
        transport.HoldPreparation = true;
        var installing = client.Execute(WorkshopCommandKind.Reset);
        transport.HoldNextDispatch = true;
        if (forged) transport.TransformNextAcknowledgement = response =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), response.Result);
            return Encode(response with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), Memory = memory });
        };
        var old = client.Execute(WorkshopCommandKind.ObserveMemory);
        var oldSequence = client.Pending!.Value.Sequence;
        transport.HoldPreparation = false;
        transport.CompletePreparation();
        var reset = await installing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(reset.Applicable);
        var prior = ReceiptAfter(client);
        transport.ReleaseDispatch();
        if (forged)
        {
            var refusal = await Assert.ThrowsAsync<ArgumentException>(() => old);
            Assert.Equal("Applied acknowledgement lacks its originating route or matching Schedule Commit.", refusal.Message);
            Assert.DoesNotContain(oldSequence, transport.CompletedAcknowledgements);
            Assert.Equal(prior, ReceiptAfter(client));
        }
        else
        {
            var stale = await old;
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), stale.Response.Result);
            Assert.Equal(reset.Response.Projection, stale.Response.Projection);
            Assert.Contains(oldSequence, transport.CompletedAcknowledgements);
        }
        Assert.Equal(reset.Response.Projection, Committed(client).Projection);
        Assert.True((await client.Execute(WorkshopCommandKind.ObserveMemory)).Applicable);
    }

    [Fact]
    public async Task FutureReadCannotInstallWorkshopTopology()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldPreparation = true };
        var client = transport.Client;
        var incumbent = Committed(client);
        WorkshopResponse terminal = default;
        transport.BeforeRecipientCommit = response => terminal = response;
        var construction = transport.Construct(Scene(new(2), new(18)));
        Assert.False(construction.IsCompleted);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(AsRead(terminal)));
        Assert.Equal(incumbent.Read.Epoch, client.Epoch);
        Assert.Equal(incumbent.Read.Bodies.Count, Committed(client).Read.Bodies.Count);
        transport.HoldPreparation = false;
        transport.CompletePreparation();
        Assert.True((await construction).Applicable);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(AsRead(terminal)));
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        Assert.True(client.TryRead(out var current));
        Assert.Equal(WorkshopResponseKind.Read, current.Kind);
        Assert.Equal(terminal.Read.Epoch, current.Read.Epoch);
        Assert.Equal(1, current.Read.Bodies.Count);
        Assert.Equal(new GpuBodyId(18), current.Read.Bodies[0].Body.Id);
    }

    [Fact]
    public async Task InitialCommitOwnsTheFirstPhysicalRead()
    {
        var checkedBeforeCommit = false;
        using var transport = new WorkshopActivationAnimationTests.NativeClient(configureTransport: driver =>
        {
            driver.BeforePrepareEndpoint = (endpoint, transition) =>
            {
                Assert.Equal(new SimulationEpoch(1), endpoint.Read.Epoch);
                Assert.Equal(default, endpoint.Read.Revision);
                Assert.Equal(default, endpoint.Read.Tick);
                Assert.Empty(endpoint.Scene!.Owners);
                var count = driver.BrowserReceiptAttempts;
                Assert.Throws<ArgumentException>(() => driver.DeliverPrepare(
                    endpoint with { Read = endpoint.Read with { Revision = new(1) } }, transition));
                Assert.Throws<ArgumentException>(() => driver.DeliverPrepare(
                    endpoint with { Cadence = new(endpoint.Cadence.Value + 1) }, transition));
                Assert.Throws<ArgumentException>(() => driver.DeliverPrepare(
                    endpoint with { Cadence = new(endpoint.Cadence.Value + 1), Projection = new(ulong.MaxValue) }, transition));
                Assert.Equal(count, driver.BrowserReceiptAttempts);
                Assert.Throws<ArgumentException>(() => driver.DeliverRead(AsRead(endpoint)));
                checkedBeforeCommit = true;
            };
        });
        Assert.True(checkedBeforeCommit);
        var committed = Committed(transport.Client);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(AsRead(committed)));
        Assert.True((await transport.Client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var current = Committed(transport.Client);
        Assert.Equal(WorkshopResponseKind.Read, current.Kind);
        Assert.Equal(committed.Read.Epoch, current.Read.Epoch);
        Assert.Equal(WorkshopSimulationPhase.Running, current.Phase);
    }

    [Fact]
    public async Task ReadOwnershipAndResultAreCheckedWithoutAnEmbeddedScene()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var battery = PlacedParts.Battery(new(12), 3, 4, 0);
        var scene = Scene(new(2), new(18));
        await transport.Construct(scene with { Instances = scene.Instances.With(battery) });
        await client.Execute(WorkshopCommandKind.Run);
        var current = Committed(client);
        Assert.True(client.TryRead(out _));
        await transport.AdvanceWithoutDelivery();
        var legitimate = transport.LatestWorkerRead;
        Assert.Null(legitimate.Scene);
        Assert.Equal(battery.Id, legitimate.Read.Electrical[0].Owner);
        var foreign = legitimate.Read.Electrical[0] with { Owner = new(18) };
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(legitimate with
        {
            Read = legitimate.Read with { Electrical = new([foreign]) }
        }));
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(legitimate with
        {
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.Busy)
        }));
        Assert.Equal("An unsuccessful publication must retain its committed physical endpoint.",
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(legitimate with
            {
                Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity)
            })).Message);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(legitimate with
        {
            Cadence = new(legitimate.Cadence.Value + 1),
            Projection = new(legitimate.Projection.Value - 1)
        }));
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(legitimate with
        {
            Projection = new(legitimate.Projection.Value - 1)
        }));
        Assert.Equal(current.Read.Tick, Committed(client).Read.Tick);
        Assert.False(client.TryRead(out _));
        transport.DeliverRead(legitimate);
        Assert.Equal(legitimate.Read.Tick, Committed(client).Read.Tick);
        Assert.Equal(battery.Id, Committed(client).Read.Electrical[0].Owner);

        transport.CorruptNextPhysicalCandidate = _ => throw new WorkshopStorageException("Injected candidate storage refusal.");
        var rejected = await transport.AdvanceFault();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), rejected.Result);
        transport.DeliverRead(rejected);
        Assert.Equal(rejected.Result, Committed(client).Result);
        Assert.True(client.TryRead(out var recorded));
        Assert.Equal(rejected.Result, recorded.Result);
        Assert.Equal(legitimate.Read.Capture, recorded.Read.Capture);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
    }

    [Fact]
    public async Task PhysicalPublicationIdentityAdvancesEvenWhenTheReadCannotReplaceAnAck()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.AdvanceWithoutDelivery();
        var older = transport.LatestWorkerRead;
        await transport.AdvanceWithoutDelivery();
        var newer = transport.LatestWorkerRead;
        var reply = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), reply.Response.Result);
        Assert.Equal(newer.Read.Tick, Committed(client).Read.Tick);
        Assert.True(client.TryRead(out _));

        transport.DeliverRead(older);
        Assert.Equal(reply.Response.Read.Revision, client.Revision);
        Assert.Equal(newer.Read.Tick, Committed(client).Read.Tick);
        Assert.False(client.TryRead(out _));
        foreach (var duplicate in new[] { older, newer with { Publication = older.Publication } })
        {
            Assert.Equal("Physical publication identity must advance within the session.",
                Assert.Throws<ArgumentException>(() => transport.DeliverRead(duplicate)).Message);
            Assert.Equal(reply.Response.Sequence, ReceiptAfter(client).Sequence);
            Assert.Equal(reply.Response.Read.Revision, client.Revision);
            Assert.False(client.TryRead(out _));
        }

        var falseFault = newer with { Phase = WorkshopSimulationPhase.Faulted,
            Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidConstruction) };
        Assert.Equal("Unreachable physical publication result or phase.",
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(falseFault)).Message);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        Assert.False(client.TryRead(out _));
        transport.DeliverRead(newer);
        Assert.Equal("Successful Running publication must advance its previous physical tick.",
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(newer with
            {
                Publication = new(newer.Publication.Value + 1)
            })).Message);
        Assert.Equal(newer.Read.Tick, Committed(client).Read.Tick);
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var paused = Committed(client);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(AsRead(paused) with { Publication = new(newer.Publication.Value + 1) }));
        Assert.True((await client.Execute(WorkshopCommandKind.Resume)).Applicable);
        await transport.AdvanceWithoutDelivery(2);
        var fresh = transport.LatestWorkerRead;
        Assert.NotEqual(newer.Projection, fresh.Projection);
        Assert.True(fresh.Publication.Value > newer.Publication.Value + 1);
        Assert.Equal("Physical publication identity must advance within the session.",
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(fresh with { Publication = newer.Publication })).Message);
        transport.DeliverRead(fresh);
        Assert.Equal(fresh.Read.Tick, Committed(client).Read.Tick);
        Assert.Equal(fresh.Publication, Committed(client).Publication);
    }

    [Fact]
    public async Task RunningOperationExhaustionPublishesTheWorkerRefusalWithoutRestamping()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient(initialOperation: new(ulong.MaxValue - 2));
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var seed = Committed(client);
        WorkshopPhysicalPublication? formed = null;
        transport.PhysicalPublication = publication => formed = publication;
        var refused = await transport.AdvanceFault();
        var packet = Assert.IsType<WorkshopPhysicalPublication>(formed);
        Assert.False(packet.Committed);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), refused.Result);
        Assert.Equal(WorkshopSimulationPhase.Running, refused.Phase);
        Assert.Equal(seed.Read.Tick, refused.Read.Tick);
        Assert.Equal(seed.Read.PhysicalRevision, refused.Read.PhysicalRevision);
        Assert.Equal(seed.Read.Revision, refused.Read.Revision);
        Assert.Equal(seed.Read.Capture, refused.Read.Capture);
        transport.DeliverRead(refused);
        Assert.Equal(refused.Result, Committed(client).Result);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
    }

    [Fact]
    public async Task PhysicalReadReceiptMustNameTheDecodedSessionAndPublication()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var seed = Committed(client);
        await transport.AdvanceWithoutDelivery();
        var first = transport.LatestWorkerRead;
        await transport.AdvanceWithoutDelivery();
        var second = transport.LatestWorkerRead;
        Assert.Equal(first.Publication.Value + 1, second.Publication.Value);
        var exact = WorkshopWireFlatBuffers.ReadIdentity(first);
        var crossed = WorkshopWireFlatBuffers.ReadIdentity(second);
        var foreign = WorkshopWireFlatBuffers.ReadIdentity(first with { Session = new(first.Session.Low, first.Session.High + 1) });
        foreach (var receipt in new[] { crossed, foreign, exact[..^1] })
        {
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(first, receipt));
            Assert.Equal(seed, Committed(client));
        }
        transport.DeliverRead(first, exact);
        Assert.Equal(first, Committed(client));
        var wide = second with { Publication = new(9_007_199_254_740_992) };
        var neighbour = WorkshopWireFlatBuffers.ReadIdentity(wide with { Publication = new(wide.Publication.Value + 1) });
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(wide, neighbour));
        Assert.Equal(first, Committed(client));
        transport.DeliverRead(wide);
        Assert.Equal(wide, Committed(client));
    }

    [Fact]
    public async Task DemonstrablyFuturePhysicalCaptureRefusesBeforeAuthorityOrPresentation()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var seed = Committed(client);
        await transport.AdvanceWithoutDelivery();
        var current = transport.LatestWorkerRead;
        var stamp = current.Read.Capture!.Value;
        var future = current with { Read = current.Read with { Capture = stamp with { Time = new(stamp.Time.Value + 1_000_000_000) } } };
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(future));
        Assert.Equal(seed, Committed(client));
        transport.DeliverRead(current);
        Assert.Equal(current, Committed(client));
    }

    [Fact]
    public async Task FutureAcknowledgementCannotWitnessProgressBeforeItsReceipt()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var seed = Committed(client);
        var receipt = ReceiptAfter(client);
        await transport.AdvanceWithoutDelivery();
        transport.TransformNextAcknowledgement = worker => Encode(worker with { Read = FutureCapture(worker.Read) });
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
        Assert.Equal(seed.Read.Tick, Committed(client).Read.Tick);
        Assert.Equal(receipt, ReceiptAfter(client));
        var genuine = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.True(genuine.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), genuine.Response.Result);
        Assert.Equal(seed.Read.Tick.Value + 1, genuine.Response.Read.Tick.Value);
    }

    private static WorkshopRead FutureCapture(WorkshopRead read)
    {
        var stamp = read.Capture!.Value;
        return read with { Capture = stamp with { Time = new(stamp.Time.Value + 1_000_000_000) } };
    }

    [Fact]
    public async Task OrdinaryReadsCannotOpenOrCompleteInstalledPlayback()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var building = Committed(client);
        var start = AsRead(building) with { Phase = WorkshopSimulationPhase.Running };
        Assert.True(client.TryRead(out _));
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(start));
        Assert.Equal(WorkshopSimulationPhase.Building, Committed(client).Phase);
        Assert.False(client.TryRead(out _));

        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(1);
        var running = Committed(client);
        Assert.True(client.TryRead(out _));
        var complete = running with { Phase = WorkshopSimulationPhase.Completed, Publication = new(running.Publication.Value + 1) };
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(complete));
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(complete with { Phase = WorkshopSimulationPhase.Faulted }));
        Assert.Equal(running, Committed(client));
        Assert.False(client.TryRead(out _));

        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), client.Epoch.Value + 1);
        var fault = await transport.AdvanceFault();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), fault.Result);
        transport.DeliverRead(fault);
        Assert.Equal(fault.Result, Committed(client).Result);
        Assert.Equal(running.Projection, Committed(client).Projection);
        var faultReceipt = ReceiptAfter(client);
        Assert.True(client.TryRead(out _));
        var repeatedFault = fault with { Publication = new(fault.Publication.Value + 1),
            Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.Capacity) };
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(repeatedFault));
        Assert.Equal(fault.Result, Committed(client).Result);
        Assert.Equal(faultReceipt, ReceiptAfter(client));
        Assert.False(client.TryRead(out _));
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(running with { Publication = new(fault.Publication.Value + 1) }));
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
    }

    [Fact]
    public async Task IdenticalAcknowledgementReadRequiresItsAdmittedSchedule()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True(client.TryRead(out var seeded));
        var valid = await client.Execute(WorkshopCommandKind.Resume);
        Assert.True(valid.Applicable);
        Assert.Equal(WorkshopRejection.WrongPhase, valid.Response.Result.Reason);
        Assert.Equal(seeded.Read.Capture, valid.Response.Read.Capture);
        Assert.True(client.TryRead(out var recorded));
        Assert.Equal(valid.Response.Result, recorded.Result);
        Assert.Equal(seeded.Read, recorded.Read);
        Assert.False(client.TryRead(out _), "Recording the result does not publish a second physical endpoint.");
        var receipt = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => Encode(response with { Projection = new(response.Projection.Value + 1) });
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Resume));
        Assert.False(client.TryRead(out _));
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.Equal(valid.Response.Projection, Committed(client).Projection);
    }

    [Fact]
    public async Task LateAcknowledgementHistoryRefusalDoesNotPublishOrComplete()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True(client.TryRead(out var seeded));
        var initial = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response =>
        {
            var capture = response.Read.Capture!.Value;
            // A structurally valid clock stamp cannot replace the capture of the same physical endpoint.
            return Encode(response with { Read = response.Read with { Capture = capture with { Time = new(capture.Time.Value + 1) } } });
        };
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Resume));
        Assert.Equal(seeded.Read.Capture, Committed(client).Read.Capture);
        Assert.Equal(seeded.Read.Revision, client.Revision);
        Assert.False(client.TryRead(out _));
        Assert.Equal(initial, ReceiptAfter(client));
        transport.HoldNextAcknowledgement = true;
        var valid = client.Execute(WorkshopCommandKind.Save);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseAcknowledgement();
        var admitted = await valid;
        Assert.True(admitted.Applicable);
        Assert.Equal(admitted.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(admitted.Response.Read.Revision, Committed(client).Read.Revision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LiveHistoryAdmitsAnExactEarlierAckAndRefusesItsRestamp(bool restamp)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var first = transport.LatestWorkerRead;
        Assert.True(client.TryRead(out _));
        var beforeHistory = SampleHistory(transport).Evidence.Latest;
        Assert.Equal(first.Read.Tick, beforeHistory!.Value.Tick);
        await transport.AdvanceWithoutDelivery();
        var second = transport.LatestWorkerRead;
        var prior = ReceiptAfter(client);
        var completed = transport.CompletedAcknowledgements.Count;
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrived;
        var held = client.Execute(WorkshopCommandKind.ObserveMemory);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var heldSequence = transport.ProducedAcknowledgements[^1];
        var capture = first.Read.Capture!.Value;
        CommandSequence earlierSequence = default;
        try
        {
            transport.TransformNextAcknowledgement = response =>
            {
                Assert.Equal(second.Read.Tick, response.Read.Tick);
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), response.Result);
                Assert.Equal(first.Projection, response.Projection);
                earlierSequence = response.Sequence;
                var endpoint = restamp ? first.Read with { Capture = capture with { Time = new(capture.Time.Value + 1) } } : first.Read;
                return Encode(response with { Read = endpoint, SourcePulse = first.SourcePulse });
            };
            var earlier = client.Execute(WorkshopCommandKind.ObserveMemory);
            if (restamp)
            {
                var error = await Assert.ThrowsAsync<ArgumentException>(() => earlier);
                Assert.Equal("A repeated physical endpoint cannot be restamped or changed.", error.Message);
                Assert.Equal(prior, ReceiptAfter(client));
                Assert.Equal(completed, transport.CompletedAcknowledgements.Count);
                Assert.False(client.TryRead(out _));
                var sent = transport.SentCommands;
                var full = await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
                Assert.Equal("Workshop command queue is full.", full.Message);
                Assert.Equal(sent, transport.SentCommands);
            }
            else
            {
                var exact = await earlier;
                Assert.True(exact.Applicable);
                Assert.Equal(first.Read.Tick, exact.Response.Read.Tick);
                Assert.Equal(capture, exact.Response.Read.Capture);
                Assert.Equal(earlierSequence, ReceiptAfter(client).Sequence);
                Assert.Equal(earlierSequence, transport.CompletedAcknowledgements[^1]);
            }
            Assert.False(held.IsCompleted);
            Assert.Equal(beforeHistory, SampleHistory(transport).Evidence.Latest);
        }
        finally { transport.ReleaseAcknowledgement(); }

        var current = await held.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(current.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), current.Response.Result);
        Assert.Equal(second.Read.Tick, current.Response.Read.Tick);
        Assert.Equal(heldSequence, ReceiptAfter(client).Sequence);
        Assert.Equal(heldSequence, transport.CompletedAcknowledgements[^1]);
        Assert.Equal(!restamp, transport.CompletedAcknowledgements.Contains(earlierSequence));
    }

    private static WorkshopPresentationSample SampleHistory(WorkshopActivationAnimationTests.NativeClient transport)
    {
        transport.Frame();
        transport.Client.TryPresent(transport.FrameNumber, out var sample);
        Assert.NotNull(sample.Evidence.Latest);
        return sample;
    }

    [Fact]
    public async Task AnAppliedHeldAcknowledgementKeepsItsOwnResultAcrossResetAndConstruct()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.HoldNextAcknowledgement = true;
        var construct = client.Execute(WorkshopCommandKind.Construct, Scene(new(2), new(18)));
        Assert.False(construct.IsCompleted);
        await client.Execute(WorkshopCommandKind.Reset);
        var newer = await transport.Construct(Scene(new(3), new(19)));
        transport.ReleaseAcknowledgement();
        var old = await construct;
        Assert.False(old.Applicable);
        Assert.Equal(WorkshopCommandOutcome.Applied, old.Response.Result.Outcome);
        Assert.Equal(old.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(newer.Response.Read.Epoch, client.Epoch);
        Assert.Equal(newer.Response.Projection, Committed(client).Projection);

        transport.HoldNextAcknowledgement = true;
        var first = client.Execute(WorkshopCommandKind.Save);
        Assert.False(first.IsCompleted);
        var second = await client.Execute(WorkshopCommandKind.Reset);
        Assert.Equal(WorkshopCommandOutcome.Applied, second.Response.Result.Outcome);
        transport.ReleaseAcknowledgement();
        var saved = await first;
        Assert.Equal(WorkshopCommandOutcome.Applied, saved.Response.Result.Outcome);
        Assert.False(saved.Applicable);
        Assert.Equal(saved.Response.Sequence.Value + 1, second.Response.Sequence.Value);
    }

    private static byte[] AppendMemoryToAppliedResume(WorkshopResponse response)
    {
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), response.Result);
        Assert.Equal(WorkshopSimulationPhase.Running, response.Phase);
        return Encode(response with { Memory = new(1, 1, 1, 1, 0, 0, 0, 0) });
    }

    public enum HeldOwner { Exact, Dispatch, LaterConstruct, LatestReset, OtherCompiledRead }

    [Theory]
    [InlineData(HeldOwner.Exact)]
    [InlineData(HeldOwner.Dispatch)]
    [InlineData(HeldOwner.LaterConstruct)]
    [InlineData(HeldOwner.LatestReset)]
    [InlineData(HeldOwner.OtherCompiledRead)]
    public async Task HeldAcknowledgementUsesTheReadOwnerAtArrival(HeldOwner owner)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var s0 = (await transport.Construct(Scene(new(2), new(20)))).Response;
        transport.HoldPreparation = true;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        transport.HoldNextDispatch = true;
        transport.HoldNextAcknowledgement = true;
        var held = client.Execute(WorkshopCommandKind.Resume);
        transport.HoldPreparation = false;
        transport.CompletePreparation();
        var s1 = (await reset).Response;
        transport.ReleaseDispatch(); // The real executor now rejects the S0 command with S1's committed read.
        Assert.False(held.IsCompleted);
        var s2 = (await transport.Construct(Scene(new(3), new(21)))).Response;
        var s3 = (await client.Execute(WorkshopCommandKind.Reset)).Response;
        var last = ReceiptAfter(client);
        transport.RewriteHeldAcknowledgement(response => owner switch
        {
            HeldOwner.Exact => response,
            HeldOwner.Dispatch => response with { Projection = s0.Projection },
            HeldOwner.LaterConstruct => response with { Projection = s2.Projection },
            HeldOwner.LatestReset => response with { Projection = s3.Projection },
            HeldOwner.OtherCompiledRead => CarryForeignRead(response, s2.Read),
            _ => throw new ArgumentOutOfRangeException(nameof(owner))
        });
        transport.ReleaseAcknowledgement();
        if (owner == HeldOwner.Exact)
        {
            var delivered = await held;
            Assert.False(delivered.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), delivered.Response.Result);
            Assert.Equal(s1.Projection, delivered.Response.Projection);
            Assert.Equal(s1.Read.Epoch, delivered.Response.Read.Epoch);
            Assert.Equal(delivered.Response.Sequence, ReceiptAfter(client).Sequence);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentException>(() => held);
            Assert.Equal(last, ReceiptAfter(client));
        }
        Assert.Equal(s3.Read.Epoch, client.Epoch);
        Assert.Equal(s3.Projection, Committed(client).Projection);
    }

    [Fact]
    public async Task ScheduleCommitUsesItsPreparedCommandAndAuthoredScene()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Scene(new(2), new(22));
        await transport.Construct(incumbent);
        var incumbentId = transport.InstalledScene.Identity;
        var candidate = Scene(new(3), new(23));
        transport.HoldPreparation = true;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        transport.HoldNextDispatch = true;
        var pending = client.Execute(WorkshopCommandKind.Construct, candidate);
        transport.HoldPreparation = false;
        transport.CompletePreparation();
        Assert.True((await reset).Applicable);
        Assert.Equal(new GpuBodyId(22), Committed(client).Read.Bodies[0].Body.Id);
        Assert.Equal(incumbent, client.Observation.Authored(client.Observation.Session, incumbentId).Value.Construction);
        transport.ReleaseDispatch();
        Assert.Equal(WorkshopRejection.StaleGeneration, (await pending).Response.Result.Reason);
        Assert.True((await transport.Construct(candidate)).Applicable);
        Assert.Equal(candidate, client.Observation.Authored(client.Observation.Session, transport.InstalledScene.Identity).Value.Construction);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
    }

    [Fact]
    public async Task AutonomousCompletionKeepsItsIncumbentSceneWhileAProposalWaits()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        var run = await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(checked((int)settings.RunTickLimit));
        var incumbent = transport.InstalledScene.Identity;
        var last = ReceiptAfter(client);
        transport.HoldNextDispatch = true;
        var proposal = client.Execute(WorkshopCommandKind.Construct, Scene(new(2), new(24)) with { Settings = settings });
        WorkshopResponse completion;
        try
        {
            await transport.CompleteRun();
            completion = Committed(client);
            Assert.Equal(WorkshopSimulationPhase.Completed, completion.Phase);
            Assert.Equal(run.Response.Read.Epoch, completion.Read.Epoch);
            Assert.Equal(WorkshopResponseKind.Read, completion.Kind);
            Assert.Null(completion.Scene);
            Assert.Equal(incumbent, transport.InstalledScene.Identity);
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(completion with { Publication = new(completion.Publication.Value + 1) }));
            Assert.Equal(completion.Publication, Committed(client).Publication);
            Assert.Equal(last, ReceiptAfter(client));
        }
        finally { transport.ReleaseDispatch(); }
        var rejected = await proposal;
        Assert.Equal(WorkshopRejection.StaleGeneration, rejected.Response.Result.Reason);
        Assert.Equal(completion.Projection, rejected.Response.Projection);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
    }

    [Theory]
    [InlineData(WorkshopCommandKind.Reset, WorkshopCommandKind.Construct, false)]
    [InlineData(WorkshopCommandKind.Reset, WorkshopCommandKind.Construct, true)]
    [InlineData(WorkshopCommandKind.Pause, WorkshopCommandKind.Reset, false)]
    [InlineData(WorkshopCommandKind.Pause, WorkshopCommandKind.Reset, true)]
    public async Task AnotherPreparedCommandCannotPublishAClaimedInvalidReadFault(
        WorkshopCommandKind installing, WorkshopCommandKind neighbor, bool forge)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        if (installing == WorkshopCommandKind.Pause) Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var prior = ReceiptAfter(client);
        var incumbent = Committed(client);
        transport.HoldAnimationPrepared = true;
        var pending = client.Execute(installing);
        var release = transport.TakeAnimationPrepared();
        var prepared = transport.ScheduleReceipts.Last(receipt => receipt.Kind == ScheduleControlKind.Prepared);
        Assert.DoesNotContain(transport.ScheduleControls,
            control => control.Projection == prepared.Projection && control.Kind == ScheduleControlKind.Commit);
        Assert.False(pending.IsCompleted);
        try
        {
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), actual.Result);
                return Encode(forge ? actual with { Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead),
                    Phase = WorkshopSimulationPhase.Faulted } : actual);
            };
            var attempt = client.Execute(neighbor, neighbor == WorkshopCommandKind.Construct ? Scene(new(2), new(18)) : null);
            if (forge)
            {
                var error = await Assert.ThrowsAsync<ArgumentException>(() => attempt);
                Assert.Equal("Faulted acknowledgement cannot be produced by this command.", error.Message);
                Assert.Equal(prior, ReceiptAfter(client));
                Assert.Equal(incumbent.Phase, Committed(client).Phase);
                Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
            }
            else
            {
                var busy = await attempt;
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busy.Response.Result);
                Assert.Equal(busy.Response.Sequence, ReceiptAfter(client).Sequence);
                Assert.Contains(busy.Response.Sequence, transport.CompletedAcknowledgements);
            }
        }
        finally
        {
            transport.HoldAnimationPrepared = false;
            release();
        }
        var installed = await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(installed.Applicable);
        Assert.Equal(WorkshopCommandOutcome.Applied, installed.Response.Result.Outcome);
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
        var actualFault = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(actualFault.Applicable);
        Assert.Equal(new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), actualFault.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreparedCommandRejectsEarlyAcknowledgementAndMatchingAbortAllowsLaterInstall(bool inject)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var initial = ReceiptAfter(client);
        var incumbent = Committed(client);
        WorkshopResponse preparing = default;
        transport.BeforePrepareEndpoint = (endpoint, _) => preparing = endpoint;
        transport.HoldAnimationPrepared = true;
        if (inject) transport.HoldInjectedAcknowledgement();
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var delayed = transport.TakeAnimationPrepared();
        var target = client.Pending!.Value;
        Assert.Contains(transport.ScheduleReceipts, control => control.Kind == ScheduleControlKind.Prepared && control.Projection == preparing.Projection);
        if (inject)
        {
            transport.InjectAcknowledgement(incumbent with
            {
                Sequence = preparing.Sequence, Scene = null,
                Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity)
            });
            await Assert.ThrowsAsync<ArgumentException>(() => reset);
            Assert.Equal(initial, ReceiptAfter(client));
            Assert.DoesNotContain(preparing.Sequence, transport.ProducedAcknowledgements);
            transport.HoldAnimationPrepared = false;
            delayed();
            var genuine = await transport.InjectedDispatch.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(WorkshopCommandOutcome.Applied, genuine.Result.Outcome);
            Assert.Equal(genuine.Projection, Committed(client).Projection);
            Assert.Equal(initial, ReceiptAfter(client));
            return;
        }
        var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: target);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancel.Response.Result);
        Assert.Contains(transport.ScheduleControls, control => control.Kind == ScheduleControlKind.Abort &&
            control.Projection == preparing.Projection && control.Recipient == WorkshopRuntimeRole.Browser);
        var interrupted = (await reset).Response;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), interrupted.Result);
        transport.HoldAnimationPrepared = false;
        delayed();
        Assert.Equal(incumbent.Read.Epoch, client.Epoch);
        Assert.Equal(incumbent.Projection, Committed(client).Projection);
        var installed = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(installed.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), installed.Response.Result);
        Assert.True(installed.Response.Projection.Value > preparing.Projection.Value);
    }

    [Fact]
    public async Task DelayedPreparedAfterCancelCannotSettleTheNextCandidate()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.HoldAnimationPrepared = true;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        var cadence = await CancelDelayed(WorkshopCommandKind.ConfigureCadence, settings);
        var installedBefore = Committed(client);
        var blocked = await client.Execute(WorkshopCommandKind.Reset);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), blocked.Response.Result);
        Assert.Equal(installedBefore.Read.Epoch, Committed(client).Read.Epoch);
        Assert.Equal(installedBefore.Projection, Committed(client).Projection);
        Assert.DoesNotContain(transport.ScheduleControls, header => header.Projection.Value > cadence.Abort.Projection.Value);
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(cadence.Abort with
        {
            Recipient = WorkshopRuntimeRole.Browser
        }, ScheduleControlKind.Prepared));
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(cadence.Abort, ScheduleControlKind.Applied));
        cadence.Deliver();
        Assert.Throws<ArgumentException>(cadence.Deliver);

        var reset = await CancelDelayed(WorkshopCommandKind.Reset);
        Assert.True(cadence.Abort.Revision.Value > reset.Abort.Revision.Value);
        Assert.True(cadence.Abort.Projection.Value < reset.Abort.Projection.Value);
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(reset.Abort with
        {
            Revision = cadence.Abort.Revision
        }, ScheduleControlKind.Prepared));
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(cadence.Abort with
        {
            Revision = reset.Abort.Revision
        }, ScheduleControlKind.Prepared));
        reset.Deliver();
        Assert.Throws<ArgumentException>(reset.Deliver);

        var receipt = ReceiptAfter(client);
        var replacing = client.Execute(WorkshopCommandKind.Reset);
        var prepared = Assert.Single(transport.ScheduleControls, header => header.Kind == ScheduleControlKind.Prepare &&
            header.Recipient == WorkshopRuntimeRole.Animation && header.Projection.Value > reset.Abort.Projection.Value);
        Assert.Throws<ArgumentException>(reset.Deliver);
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.DoesNotContain(transport.ScheduleControls, header => header.Kind == ScheduleControlKind.Commit && header.Projection == prepared.Projection);
        Assert.False(replacing.IsCompleted);
        transport.HoldAnimationPrepared = false;
        transport.ReleaseAnimationPrepared();
        var installed = await replacing;
        Assert.True(installed.Applicable);
        Assert.Equal(prepared.Projection, installed.Response.Projection);

        async Task<(Action Deliver, ScheduleControlHeader Abort)> CancelDelayed(WorkshopCommandKind kind, WorkshopCadenceSettings? configured = null)
        {
            var abandoned = client.Execute(kind, settings: configured);
            var delayed = transport.TakeAnimationPrepared();
            var cancelled = await client.CancelPending();
            Assert.Equal(WorkshopCommandOutcome.Applied, cancelled.Response.Result.Outcome);
            var interrupted = await abandoned;
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), interrupted.Response.Result);
            var abort = transport.ScheduleControls.Last(header => header.Kind == ScheduleControlKind.Abort && header.Recipient == WorkshopRuntimeRole.Animation);
            return (delayed, abort);
        }
    }

    [Fact]
    public async Task CancelledPrepareDebtAllowsRunningTicksAndThenDrainsAtAutonomousCompletion()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(checked((int)settings.RunTickLimit - 1));
        transport.HoldAnimationPrepared = true;
        var pending = client.Execute(WorkshopCommandKind.Reset);
        var delayed = transport.TakeAnimationPrepared();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.CancelPending()).Response.Result.Outcome);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await pending).Response.Result);
        await transport.Advance(1);
        var terminal = Committed(client);
        Assert.Equal(WorkshopSimulationPhase.Running, terminal.Phase);
        Assert.Equal(settings.RunTickLimit, terminal.Read.Tick.Value);

        var count = transport.ScheduleControls.Count;
        transport.HoldAnimationPrepared = false;
        var completion = transport.CompleteRun();
        Assert.False(completion.IsCompleted);
        Assert.Equal(count, transport.ScheduleControls.Count);
        delayed();
        await completion;
        var completed = Committed(client);
        Assert.Equal(WorkshopSimulationPhase.Completed, completed.Phase);
        Assert.Equal(terminal.Read.Tick, completed.Read.Tick);
        Assert.Equal(terminal.Read.PhysicalRevision, completed.Read.PhysicalRevision);
        Assert.Contains(transport.ScheduleReceipts, receipt => receipt.Projection == completed.Projection &&
            receipt.Kind == ScheduleControlKind.Presented);
    }

    public enum InstalledReply { Applied, Rejected, Restamped, WrongPhase }

    [Theory]
    [InlineData(InstalledReply.Applied)]
    [InlineData(InstalledReply.Rejected)]
    [InlineData(InstalledReply.Restamped)]
    [InlineData(InstalledReply.WrongPhase)]
    public async Task CommittedCommandAcceptsOnlyItsCoherentAppliedAcknowledgement(InstalledReply variant)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var initial = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => Encode(variant switch
        {
            InstalledReply.Applied => response,
            InstalledReply.Rejected => response with { Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity) },
            InstalledReply.Restamped => response with { Read = Restamped(response.Read) },
            InstalledReply.WrongPhase => response with { Phase = WorkshopSimulationPhase.Paused },
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        });
        var run = client.Execute(WorkshopCommandKind.Run);
        if (variant == InstalledReply.Applied)
        {
            var accepted = await run;
            Assert.True(accepted.Applicable);
            Assert.Equal(accepted.Response.Sequence, ReceiptAfter(client).Sequence);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentException>(() => run);
            Assert.Equal(initial, ReceiptAfter(client));
            transport.HoldNextAcknowledgement = true;
            var second = client.Execute(WorkshopCommandKind.Save);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
            transport.ReleaseAcknowledgement();
            Assert.Equal(WorkshopRejection.WrongPhase, (await second).Response.Result.Reason);
        }
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        Assert.Equal(transport.Schedule.World.Epoch, Committed(client).Projection);
    }

    private static WorkshopRead Restamped(WorkshopRead read)
    {
        var stamp = read.Capture!.Value;
        return read with { Capture = stamp with { Time = new(stamp.Time.Value + 1) } };
    }

    public enum RunProgress { Genuine, RepeatedAuthority, InsufficientAuthority, PreAnchorCapture }

    [Theory]
    [InlineData(RunProgress.Genuine)]
    [InlineData(RunProgress.RepeatedAuthority)]
    [InlineData(RunProgress.InsufficientAuthority)]
    [InlineData(RunProgress.PreAnchorCapture)]
    public async Task CommittedRunAcknowledgementCanCarryLaterProgressUnderItsOwnSchedule(RunProgress progress)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(1);
        await client.Execute(WorkshopCommandKind.Reset);
        var previous = ReceiptAfter(client);
        transport.HoldNextAcknowledgement = true;
        transport.BeforeRecipientCommit = _ => transport.AdvanceWorkerClock(2_000_000);
        var run = client.Execute(WorkshopCommandKind.Run);
        transport.BeforeRecipientCommit = null;
        var anchor = Committed(client);
        var capture = anchor.Read.Capture!.Value;
        Assert.True(client.TryRead(out var installedSeed));
        Assert.Equal(anchor.Read.Tick, installedSeed.Read.Tick);
        var later = await transport.AdvanceWithoutDelivery(2);
        Assert.Equal(anchor.Read.Tick.Value + 2, later.Tick.Value);
        Assert.True(later.Revision.Value > anchor.Read.Revision.Value);
        var installed = transport.Schedule.MasterNativeOrigin.Value + transport.Schedule.World.AnchorMaster.Value;
        var between = capture.Time.Value + 1_000_000;
        Assert.True(capture.Time.Value < between && between < installed);
        later = progress switch
        {
            RunProgress.RepeatedAuthority => later with { Revision = anchor.Read.Revision },
            RunProgress.InsufficientAuthority => later with { Revision = new(anchor.Read.Revision.Value + 1) },
            RunProgress.PreAnchorCapture => later with { Capture = capture with { Time = new(between) } },
            _ => later
        };
        transport.RewriteHeldAcknowledgement(reply => reply with { Read = later, SourcePulse = new(later.Tick.Value) });
        transport.ReleaseAcknowledgement();
        if (progress == RunProgress.Genuine)
        {
            var admitted = await run;
            Assert.True(admitted.Applicable);
            Assert.Equal(anchor.Projection, admitted.Response.Projection);
            Assert.Equal(later.Tick, Committed(client).Read.Tick);
            Assert.Equal(later.Revision, Committed(client).Read.Revision);
            Assert.Equal(admitted.Response.Sequence, ReceiptAfter(client).Sequence);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentException>(() => run);
            Assert.Equal(anchor.Read.Tick, Committed(client).Read.Tick);
            Assert.Equal(previous, ReceiptAfter(client));
            Assert.False(client.TryRead(out _));
        }
    }

    public enum OrdinaryProgress { CaptureBetweenSeedAndAnchor, RepeatedAuthority, InsufficientAuthority, EarlyTickCapture, ExtraPhysicalCommit, ExtraAuthority, ForeignMotionCadence }

    [Theory]
    [InlineData(OrdinaryProgress.CaptureBetweenSeedAndAnchor, false)]
    [InlineData(OrdinaryProgress.CaptureBetweenSeedAndAnchor, true)]
    [InlineData(OrdinaryProgress.RepeatedAuthority, false)]
    [InlineData(OrdinaryProgress.RepeatedAuthority, true)]
    [InlineData(OrdinaryProgress.InsufficientAuthority, false)]
    [InlineData(OrdinaryProgress.InsufficientAuthority, true)]
    [InlineData(OrdinaryProgress.EarlyTickCapture, false)]
    [InlineData(OrdinaryProgress.EarlyTickCapture, true)]
    [InlineData(OrdinaryProgress.ExtraPhysicalCommit, false)]
    [InlineData(OrdinaryProgress.ExtraPhysicalCommit, true)]
    [InlineData(OrdinaryProgress.ForeignMotionCadence, false)]
    [InlineData(OrdinaryProgress.ForeignMotionCadence, true)]
    [InlineData(OrdinaryProgress.ExtraAuthority, false)]
    [InlineData(OrdinaryProgress.ExtraAuthority, true)]
    public async Task ReadAndNonInstallingAcknowledgementShareScheduleProgress(OrdinaryProgress fault, bool acknowledgement)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.BeforeRecipientCommit = _ => transport.AdvanceWorkerClock(2_000_000);
        var seed = (await client.Execute(WorkshopCommandKind.Run)).Response.Read;
        var owner = Committed(client);
        Assert.True(client.TryRead(out _));
        var receipt = ReceiptAfter(client);
        var ticks = fault == OrdinaryProgress.InsufficientAuthority ? 2 : 1;
        var read = await transport.AdvanceWithoutDelivery(ticks);
        var publication = transport.LatestWorkerRead;
        var capture = seed.Capture!.Value;
        var anchor = transport.Schedule.MasterNativeOrigin.Value + transport.Schedule.World.AnchorMaster.Value;
        var beforeAnchor = capture.Time.Value + 1_000_000;
        Assert.True(capture.Time.Value < beforeAnchor && beforeAnchor < anchor);
        Assert.Equal(seed.Tick.Value + (ulong)ticks, read.Tick.Value);
        var forged = fault switch
        {
            OrdinaryProgress.CaptureBetweenSeedAndAnchor => read with { Capture = capture with { Time = new(beforeAnchor) } },
            OrdinaryProgress.RepeatedAuthority => read with { Revision = seed.Revision },
            OrdinaryProgress.EarlyTickCapture => read with { Capture = capture with { Time = new(anchor + 1) } },
            OrdinaryProgress.ExtraPhysicalCommit => read with { PhysicalRevision = new(read.PhysicalRevision.Value + 1) },
            OrdinaryProgress.ExtraAuthority => read with { Revision = new(read.Revision.Value + 1) },
            OrdinaryProgress.ForeignMotionCadence => read with { Motion = EmptyBodyMotionWithEightSteps(read) },
            _ => read with { Revision = new(seed.Revision.Value + 1) }
        };

        if (acknowledgement)
        {
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), actual.Result);
                return Encode(actual with { Read = forged });
            };
            await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
        }
        else
        {
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(publication with { Read = forged }));
        }
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.Equal(owner, Committed(client));
        Assert.False(client.TryRead(out _));

        if (acknowledgement)
        {
            var valid = await client.Execute(WorkshopCommandKind.ObserveMemory);
            Assert.True(valid.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), valid.Response.Result);
            Assert.Equal(receipt.Sequence.Value + 2, valid.Response.Sequence.Value);
        }
        else transport.DeliverRead(publication);
        Assert.Equal(read, Committed(client).Read);
    }

    private static PhysicsMotionRead EmptyBodyMotionWithEightSteps(WorkshopRead read)
    {
        Assert.Equal(0, read.Bodies.Count);
        Assert.Equal(4u, read.Motion!.Substeps);
        var motion = new byte[PhysicsMotionRead.HeaderBytes];
        const uint steps = 8;
        var last = checked((uint)read.Tick.Value * steps);
        BinaryPrimitives.WriteUInt32LittleEndian(motion.AsSpan(PhysicsMotionRead.SubstepsOffset), steps);
        BinaryPrimitives.WriteUInt32LittleEndian(motion.AsSpan(PhysicsMotionRead.FirstOrdinalOffset), last - steps);
        BinaryPrimitives.WriteUInt32LittleEndian(motion.AsSpan(PhysicsMotionRead.LastOrdinalOffset), last);
        return PhysicsMotionRead.Decode(motion, read.Bodies, read.Tick);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StepAcknowledgementCannotInventAnotherPhysicalCommit(bool changed)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await client.Execute(WorkshopCommandKind.Pause);
        var receipt = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = actual => Encode(changed ? actual with
        {
            Read = actual.Read with { PhysicalRevision = new(actual.Read.PhysicalRevision.Value + 1) }
        } : actual);
        var step = client.Execute(WorkshopCommandKind.Step);
        if (changed)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => step);
            Assert.Equal(receipt, ReceiptAfter(client));
        }
        else
        {
            var valid = await step;
            Assert.True(valid.Applicable);
            Assert.Equal(valid.Response.Sequence, ReceiptAfter(client).Sequence);
        }
        Assert.Equal(new PhysicalCommitRevision(1), Committed(client).Read.PhysicalRevision);
        Assert.Equal(new SimulationTick(1), Committed(client).Read.Tick);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AppliedSaveMustOwnExactlyItsNextRevision(int progress)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var prior = Committed(client);
        var receipt = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, actual.Result.Outcome);
            return Encode(actual with { Read = actual.Read with { Revision = new(prior.Read.Revision.Value + (ulong)progress) } });
        };
        var save = client.Execute(WorkshopCommandKind.Save);
        if (progress == 1)
        {
            var valid = await save;
            Assert.True(valid.Applicable);
            Assert.Equal(new AuthorityRevision(prior.Read.Revision.Value + 1), Committed(client).Read.Revision);
            Assert.Equal(valid.Response.Sequence, ReceiptAfter(client).Sequence);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentException>(() => save);
            Assert.Equal(prior, Committed(client));
            Assert.Equal(receipt, ReceiptAfter(client));
            transport.HoldNextAcknowledgement = true;
            var valid = client.Execute(WorkshopCommandKind.Resume);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Resume));
            transport.ReleaseAcknowledgement();
            await Assert.ThrowsAsync<ArgumentException>(() => valid);
            Assert.Equal(receipt, ReceiptAfter(client));
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.DisposeAsync().AsTask());
        }
    }

    [Fact]
    public async Task StoppedAcknowledgementCannotLeaveItsAdmittedAnchor()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var offAnchor = await transport.AdvanceWithoutDelivery();
        using var paused = new WorkshopActivationAnimationTests.NativeClient();
        var subject = paused.Client;
        await subject.Execute(WorkshopCommandKind.Run);
        var pause = await subject.Execute(WorkshopCommandKind.Pause);
        Assert.True(offAnchor.Tick.Value > pause.Response.Read.Tick.Value);
        var previous = ReceiptAfter(subject);
        Assert.True(subject.TryRead(out _));
        paused.TransformNextAcknowledgement = response => Encode(response with { Read = offAnchor, SourcePulse = new(offAnchor.Tick.Value) });
        await Assert.ThrowsAsync<ArgumentException>(() => subject.Execute(WorkshopCommandKind.Save));
        Assert.Equal(previous, ReceiptAfter(subject));
        Assert.Equal(pause.Response.Read.Tick, Committed(subject).Read.Tick);
        Assert.False(subject.TryRead(out _));
        var valid = await subject.Execute(WorkshopCommandKind.Save);
        Assert.True(valid.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), valid.Response.Result);
        Assert.Equal(pause.Response.Read.Tick, valid.Response.Read.Tick);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveCannotPublishRunningUnderABuildingSchedule(bool nonNoneReason)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var initial = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => Encode(nonNoneReason
            ? response with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.Busy) }
            : response with { Phase = WorkshopSimulationPhase.Running });
        Assert.True(client.TryRead(out _));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Save));
        Assert.False(client.TryRead(out _));
        Assert.Equal(initial, ReceiptAfter(client));
        Assert.Equal(WorkshopSimulationPhase.Building, Committed(client).Phase);
        transport.HoldNextAcknowledgement = true;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseAcknowledgement();
        await Assert.ThrowsAsync<ArgumentException>(() => reset);
        Assert.Equal(initial, ReceiptAfter(client));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.DisposeAsync().AsTask());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TransientWorkerRefusalsRetainTheirResultsWithoutChangingInstalledPlayback(bool stale)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        if (stale) await transport.AdvanceWithoutDelivery();
        var hold = new TaskCompletionSource();
        transport.BeforeWorkerPrepared = _ => new(hold.Task);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        try
        {
            var refused = await client.Execute(WorkshopCommandKind.Save);
            Assert.Equal(WorkshopSimulationPhase.Resetting, refused.Response.Phase);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected,
                stale ? WorkshopRejection.StaleGeneration : WorkshopRejection.Busy), refused.Response.Result);
            Assert.False(refused.Applicable);
            Assert.Equal(refused.Response.Result, ReceiptAfter(client).Result);
            Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        }
        finally { hold.SetResult(); }
        Assert.True((await reset).Applicable);
    }

    [Fact]
    public async Task ResetAcknowledgementUsesOrderAtCommitAfterDrainingAnOlderRead()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(1);
        var incumbent = Committed(client);
        await transport.AdvanceWithoutDelivery();
        var old = transport.LatestWorkerRead;
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(old with { Publication = incumbent.Publication }));
        Assert.Equal(incumbent, Committed(client));
        transport.HoldPreparation = true;
        transport.BeforePrepareEndpoint = (candidate, transition) =>
        {
            var count = transport.ScheduleReceipts.Count;
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(candidate, transition));
            Assert.Equal(count, transport.ScheduleReceipts.Count);
        };
        transport.BeforeNextPrepare = _ => transport.DeliverRead(old);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        Assert.Equal(old.Read.Tick, Committed(client).Read.Tick);
        transport.HoldPreparation = false;
        transport.CompletePreparation();
        var settled = await reset;
        Assert.True(settled.Applicable);
        Assert.Equal(settled.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.NotEqual(old.Read.Epoch, Committed(client).Read.Epoch);
        Assert.Equal(default, Committed(client).Read.Tick);
    }

    public enum FaultNeighbour { None, Busy, StaleGeneration, AlreadyCommitted }

    [Theory]
    [InlineData(FaultNeighbour.None)]
    [InlineData(FaultNeighbour.Busy)]
    [InlineData(FaultNeighbour.StaleGeneration)]
    [InlineData(FaultNeighbour.AlreadyCommitted)]
    public async Task PauseWrongPhaseMayOvertakeTheActualFaultRead(FaultNeighbour neighbour)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var running = Committed(client);
        WorkshopResponse? earlierPublication = null;
        if (neighbour == FaultNeighbour.StaleGeneration)
        {
            await transport.AdvanceWithoutDelivery();
            earlierPublication = transport.LatestWorkerRead;
        }
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), running.Read.Epoch.Value + 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<WorkshopDelivery>? second = null;
        CommandSequence pendingSequence = default;
        var tick = transport.AdvanceWithHeldDelivery(release.Task, () => draining.SetResult(), () =>
        {
            var pending = client.Pending!.Value;
            Assert.Equal(pendingSequence, pending.Sequence);
            second = neighbour switch
            {
                FaultNeighbour.Busy => client.Execute(WorkshopCommandKind.Reset),
                FaultNeighbour.StaleGeneration => client.Execute(WorkshopCommandKind.Save),
                FaultNeighbour.AlreadyCommitted => client.Execute(WorkshopCommandKind.Cancel, target: pending),
                _ => null
            };
        });
        var pause = client.Execute(WorkshopCommandKind.Pause);
        pendingSequence = client.Pending!.Value.Sequence;
        try
        {
            await draining.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(tick.IsCompleted);
            Assert.False(pause.IsCompleted);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), await tick);
        var refused = await pause;
        Assert.False(refused.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), refused.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, refused.Response.Phase);
        if (second is not null)
        {
            var other = await second.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var reason = neighbour switch
            {
                FaultNeighbour.Busy => WorkshopRejection.Busy,
                FaultNeighbour.StaleGeneration => WorkshopRejection.StaleGeneration,
                FaultNeighbour.AlreadyCommitted => WorkshopRejection.AlreadyCommitted,
                _ => throw new ArgumentOutOfRangeException(nameof(neighbour))
            };
            Assert.False(other.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, reason), other.Response.Result);
            Assert.Equal(new CommandSequence(pendingSequence.Value + 1), other.Response.Sequence);
            Assert.Equal(running.Projection, other.Response.Projection);
            Assert.Equal(WorkshopSimulationPhase.Faulted, other.Response.Phase);
            Assert.Contains(client.Observation.Receipts(client.Observation.Session, default).Value!,
                row => row.Sequence == other.Response.Sequence && row.Result == other.Response.Result);
        }
        Assert.Contains(client.Observation.Receipts(client.Observation.Session, default).Value!,
            row => row.Sequence == refused.Response.Sequence && row.Result == refused.Response.Result);
        Assert.Equal(running.Read.Tick, Committed(client).Read.Tick);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        var memory = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), memory.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, memory.Response.Phase);
        Assert.False(memory.Applicable);
        Assert.Equal(memory.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(running, Committed(client));
        if (earlierPublication is { } witnessed)
        {
            transport.DeliverRead(witnessed);
            Assert.Equal(witnessed.Publication, Committed(client).Publication);
            Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        }
        var fault = transport.ReleasePhysicalRead();
        Assert.Equal(running.Projection, fault.Projection);
        Assert.Equal(fault.Publication, Committed(client).Publication);
        Assert.Equal(fault.Result, Committed(client).Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.QueryMemory()).Result.Outcome);
    }


    [Fact]
    public async Task FaultedResetCapacityCompletesItsLeaseBeforeTheTypedFaultPublishes()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var running = Committed(client);
        transport.HoldAnimationPrepared = true;
        var abandoned = client.Execute(WorkshopCommandKind.Reset);
        var target = client.Pending!.Value;
        var owed = transport.TakeAnimationPrepared();
        var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: target);
        Assert.Equal(WorkshopCommandOutcome.Applied, cancel.Response.Result.Outcome);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await abandoned).Response.Result);
        transport.HoldAnimationPrepared = false;

        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), running.Read.Epoch.Value + 1);
        var tick = await transport.AdvanceWithHeldDelivery(Task.CompletedTask, () => { });
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), tick);
        var controls = transport.ScheduleControls.Count;
        var refusal = await client.Execute(WorkshopCommandKind.Reset);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), refusal.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, refusal.Response.Phase);
        Assert.Equal(running.Projection, refusal.Response.Projection);
        Assert.False(refusal.Applicable);
        Assert.Equal(refusal.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(controls, transport.ScheduleControls.Count);
        Assert.Equal(running.Projection, Committed(client).Projection);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        var published = transport.ReleasePhysicalRead();
        Assert.Equal(tick, published.Result);
        Assert.Equal(published.Publication, Committed(client).Publication);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        owed();
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
    }

    [Theory]
    [InlineData(WorkshopRejection.None)]
    [InlineData(WorkshopRejection.Transport)]
    [InlineData(WorkshopRejection.Capacity)]
    public async Task ExactCancellationOwnsOnlyTheTargetsCancelledReply(WorkshopRejection substituted)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldAnimationPrepared = true };
        var client = transport.Client;
        var incumbent = Committed(client);
        var terminal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var targetSequence = new CommandSequence(ReceiptAfter(client).Sequence.Value + 1);
        transport.BeforeTerminalIngress = reply => reply.Sequence == targetSequence ? terminal.Task : Task.CompletedTask;
        transport.TransformNextAcknowledgement = reply =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), reply.Result);
            return Encode(substituted == WorkshopRejection.None ? reply : reply with
            {
                Result = new(WorkshopCommandOutcome.Rejected, substituted)
            });
        };
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var prepared = transport.TakeAnimationPrepared();
        var cancel = await client.CancelPending();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancel.Response.Result);
        Assert.False(reset.IsCompleted);
        Assert.Equal(incumbent.Read.Revision.Value + 1, client.Revision.Value);
        var receipt = ReceiptAfter(client);
        transport.HoldAnimationPrepared = false;
        prepared();
        terminal.SetResult();
        if (substituted == WorkshopRejection.None)
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await reset).Response.Result);
            Assert.Equal(targetSequence, ReceiptAfter(client).Sequence);
        }
        else
        {
            await Assert.ThrowsAsync<ArgumentException>(() => reset);
            Assert.Equal(receipt, ReceiptAfter(client));
            transport.HoldNextAcknowledgement = true;
            var other = client.Execute(WorkshopCommandKind.ObserveMemory);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
            transport.ReleaseAcknowledgement();
            Assert.Equal(WorkshopCommandOutcome.Applied, (await other).Response.Result.Outcome);
        }
        Assert.Equal(incumbent.Projection, Committed(client).Projection);
        Assert.Equal(cancel.Response.Read.Revision, client.Revision);
    }

    [Fact]
    public async Task UnsolicitedCancellationCannotSettleAnUnmarkedLease()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var before = Committed(client);
        var receipt = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), actual.Result);
            return Encode(actual with { Result = new(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled) });
        };
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Pause));
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.Equal(before.Read.Revision, client.Revision);
        transport.HoldNextAcknowledgement = true;
        var queried = client.Execute(WorkshopCommandKind.ObserveMemory);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
        transport.ReleaseAcknowledgement();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await queried).Response.Result.Outcome);
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
    }

    public enum CancelExhaustionForgery { WrongTarget, WrongPhase, AlreadyCommitted, Building, Admitting, MaximumAuthorityFault }

    [Theory]
    [InlineData(CancelExhaustionForgery.WrongTarget, false)]
    [InlineData(CancelExhaustionForgery.WrongPhase, false)]
    [InlineData(CancelExhaustionForgery.AlreadyCommitted, false)]
    [InlineData(CancelExhaustionForgery.AlreadyCommitted, true)]
    [InlineData(CancelExhaustionForgery.Building, true)]
    [InlineData(CancelExhaustionForgery.Admitting, true)]
    [InlineData(CancelExhaustionForgery.MaximumAuthorityFault, true)]
    public async Task CancelExhaustionRequiresTheExactLiveOriginalTargetWithoutAbortingIt(CancelExhaustionForgery forgery, bool beforePrepare)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient(initialOperation: new(ulong.MaxValue - 2))
            { HoldAnimationPrepared = !beforePrepare };
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (beforePrepare)
            transport.BeforeWorkerPrepared = _ =>
            {
                reached.SetResult();
                return new(hold.Task);
            };
        var client = transport.Client;
        var before = Committed(client);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        if (beforePrepare) await reached.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var target = client.Pending!.Value;
        Action owed = beforePrepare ? hold.SetResult : transport.TakeAnimationPrepared();
        var wrong = target with { Revision = new(1) };
        var unrelated = await client.Execute(WorkshopCommandKind.Cancel, target: wrong);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), unrelated.Response.Result);
        var actual = await client.Execute(WorkshopCommandKind.Cancel, target: target);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), actual.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Resetting, actual.Response.Phase);
        Assert.False(actual.Applicable);
        Assert.False(reset.IsCompleted);
        Assert.Equal(actual.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(before.Read.Revision, client.Revision);

        transport.TransformNextAcknowledgement = reply =>
        {
            Assert.Equal(WorkshopSimulationPhase.Resetting, reply.Phase);
            Assert.Equal(before.Read.Revision, reply.Read.Revision);
            Assert.Equal(forgery == CancelExhaustionForgery.WrongTarget ? unrelated.Response.Result : actual.Response.Result, reply.Result);
            return Encode(forgery switch
            {
                CancelExhaustionForgery.WrongTarget => reply with { Result = actual.Response.Result },
                CancelExhaustionForgery.WrongPhase => reply with { Phase = WorkshopSimulationPhase.Admitting },
                CancelExhaustionForgery.AlreadyCommitted => reply with { Result = unrelated.Response.Result },
                CancelExhaustionForgery.Building => reply with { Result = unrelated.Response.Result, Phase = WorkshopSimulationPhase.Building },
                CancelExhaustionForgery.Admitting => reply with { Result = unrelated.Response.Result, Phase = WorkshopSimulationPhase.Admitting },
                CancelExhaustionForgery.MaximumAuthorityFault => reply with { Phase = WorkshopSimulationPhase.Faulted,
                    Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted),
                    Read = reply.Read with { Revision = new(ulong.MaxValue) } },
                _ => throw new ArgumentOutOfRangeException(nameof(forgery))
            });
        };
        var forgedTarget = forgery == CancelExhaustionForgery.WrongTarget ? wrong : target;
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Cancel, target: forgedTarget));
        Assert.Equal(actual.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(before.Read.Revision, client.Revision);
        Assert.DoesNotContain(transport.ScheduleControls, header => header.Kind == ScheduleControlKind.Abort);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Dispose));
        transport.HoldAnimationPrepared = false;
        owed();
        Assert.True((await reset.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Applicable);
    }

    [Fact]
    public async Task ExactOuterTerminalSettlesTargetEvenWhenItsPayloadRefuses()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var before = Committed(client);
        var prior = ReceiptAfter(client);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.NextAcknowledgementArrival = arrived;
        transport.HoldNextAcknowledgement = true;
        transport.RewriteNextDispatch = command => command with { Epoch = new(command.Epoch.Value + 1) };
        transport.TransformNextAcknowledgement = terminal =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), terminal.Result);
            return Encode(terminal with { Sequence = new(terminal.Sequence.Value + 10) });
        };
        var pending = client.Execute(WorkshopCommandKind.Reset);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var target = client.Pending!.Value;
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.False(pending.IsCompleted);
        var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: target);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), cancel.Response.Result);
        Assert.Equal(cancel.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(before.Read.Revision, client.Revision);
        transport.ReleaseAcknowledgement();
        await Assert.ThrowsAsync<ArgumentException>(() => pending);
        Assert.Equal(cancel.Response.Sequence, ReceiptAfter(client).Sequence);

        transport.HoldNextAcknowledgement = true;
        var independent = client.Execute(WorkshopCommandKind.ObserveMemory);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
        transport.ReleaseAcknowledgement();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await independent).Response.Result.Outcome);
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    public async Task AbortAfterCancelSendCannotSettleItsOwnTarget(bool forgedCancel, bool earlyTarget, bool consumedEarly)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldAnimationPrepared = true };
        var client = transport.Client;
        var before = Committed(client);
        var prior = ReceiptAfter(client);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (earlyTarget)
        {
            transport.HoldInjectedAcknowledgement();
            transport.HoldNextAcknowledgement = !consumedEarly;
            transport.NextAcknowledgementArrival = arrived;
        }
        var pending = client.Execute(WorkshopCommandKind.Reset);
        var target = client.Pending!.Value;
        var owed = transport.TakeAnimationPrepared();
        if (earlyTarget)
        {
            transport.InjectAcknowledgement(before with
            {
                Sequence = new(target.Sequence.Value + 10), Scene = null,
                Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity)
            });
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            if (consumedEarly)
            {
                await Assert.ThrowsAsync<ArgumentException>(() => pending);
                Assert.Equal(prior, ReceiptAfter(client));
                Assert.Equal(before.Read.Revision, client.Revision);
            }
        }
        var terminalHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeTerminalIngress = terminal => terminal.Sequence == target.Sequence ? terminalHeld.Task : Task.CompletedTask;
        if (forgedCancel)
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), actual.Result);
                Assert.Contains(transport.ScheduleControls, control => control.Kind == ScheduleControlKind.Abort &&
                    control.Recipient == WorkshopRuntimeRole.Browser && control.Projection.Value > before.Projection.Value);
                return Encode(actual with
                {
                    Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted),
                    Read = before.Read
                });
            };
        try
        {
            if (forgedCancel)
            {
                await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Cancel, target: target));
                Assert.Equal(prior, ReceiptAfter(client));
                Assert.Equal(before.Read.Revision, client.Revision);
                await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
            }
            else
            {
                var genuine = await client.Execute(WorkshopCommandKind.Cancel, target: target);
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), genuine.Response.Result);
                Assert.Equal(genuine.Response.Sequence, ReceiptAfter(client).Sequence);
                Assert.Equal(before.Read.Revision.Value + 1, client.Revision.Value);
                Assert.Null(client.Pending);
            }
            Assert.Equal(consumedEarly, pending.IsCompleted);
            Assert.Equal(before.Projection, Committed(client).Projection);
        }
        finally
        {
            terminalHeld.TrySetResult();
            if (earlyTarget && !consumedEarly) transport.ReleaseAcknowledgement();
            transport.HoldAnimationPrepared = false;
            owed();
        }
        if (forgedCancel || earlyTarget)
            await Assert.ThrowsAsync<ArgumentException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        else
        {
            var cancelled = await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(target.Sequence, cancelled.Response.Sequence);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), cancelled.Response.Result);
            Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        }
        if (earlyTarget)
        {
            var cancelled = await transport.InjectedDispatch.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), cancelled.Result);
            if (!forgedCancel) Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        }
        if (forgedCancel)
        {
            var stalled = await Assert.ThrowsAsync<InvalidOperationException>(() => client.DisposeAsync().AsTask());
            Assert.Equal("Workshop command queue is full.", stalled.Message);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedEarlyAuthoredLeaseKeepsOwnershipUntilRealCommitOrRetirement(bool retire)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldAnimationPrepared = true };
        var client = transport.Client;
        var initial = Committed(client);
        var prior = ReceiptAfter(client);
        var construction = Scene(new(2), new(27));
        transport.HoldInjectedAcknowledgement();
        var pending = client.Execute(WorkshopCommandKind.Construct, construction);
        var target = client.Pending!.Value;
        var owed = transport.TakeAnimationPrepared();
        transport.InjectAcknowledgement(initial with
        {
            Sequence = new(target.Sequence.Value + 10), Scene = null,
            Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity)
        });
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentException>(() => pending.WaitAsync(timeout, cancellation));
        Assert.Equal(target, client.Pending);
        Assert.Equal(prior, ReceiptAfter(client));
        var authoredId = new CompiledSceneId(target.Sequence.Value);
        Assert.Equal(construction, client.Observation.Authored(client.Observation.Session, authoredId).Value.Construction);

        if (retire)
        {
            transport.RetireTransport("Simulation worker failed.");
            Assert.Equal(WorkshopTransportState.Indeterminate, client.TransportState);
            Assert.Null(client.Pending);
            await client.DisposeAsync();
            return;
        }
        owed();
        var settled = await transport.InjectedDispatch.WaitAsync(timeout, cancellation);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), settled.Result);
        Assert.Null(client.Pending);
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.Equal(authoredId, transport.InstalledScene.Identity);
        Assert.Equal(construction, client.Observation.Authored(client.Observation.Session, authoredId).Value.Construction);
        var save = await client.Execute(WorkshopCommandKind.Save);
        Assert.True(save.Applicable);
        Assert.Equal(save.Response.Sequence, ReceiptAfter(client).Sequence);
    }

    [Fact]
    public async Task DiagnosticCallbackKeepsAnExactPreparedCommandLive()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldAnimationPrepared = true };
        var client = transport.Client;
        var pending = client.Execute(WorkshopCommandKind.Construct, Scene(new(2), new(27)));
        var target = client.Pending!.Value;
        var owed = transport.TakeAnimationPrepared();
        transport.ReportObservationFailure("Observation unavailable.");
        Assert.Equal("Observation unavailable.", client.Observation.Terminal!.Value.Detail);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
        Assert.Equal(target, client.Pending);
        Assert.False(pending.IsCompleted);
        owed();
        var settled = await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(settled.Applicable);
        Assert.Equal(target.Sequence, settled.Response.Sequence);
        Assert.Null(client.Pending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AbortBeforeCancelSendAllowsOnlyTheExactRefusal(bool forgedApplied)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var before = Committed(client);
        var prior = ReceiptAfter(client);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminalArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.AfterRecipientPrepared = _ => ValueTask.FromException(new WorkshopInstallationException());
        transport.BeforeTerminalIngress = response =>
        {
            if (response.Result != new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Transport))
                return Task.CompletedTask;
            terminalArrived.TrySetResult();
            return held.Task;
        };
        var pending = client.Execute(WorkshopCommandKind.Reset);
        try
        {
            await terminalArrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var target = client.Pending!.Value;
            Assert.Contains(transport.ScheduleControls, control => control.Kind == ScheduleControlKind.Abort &&
                control.Recipient == WorkshopRuntimeRole.Browser && control.Projection.Value > before.Projection.Value);
            transport.TransformNextAcknowledgement = reply =>
            {
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), reply.Result);
                return Encode(forgedApplied ? reply with
                {
                    Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                    Read = reply.Read with { Revision = new(before.Read.Revision.Value + 1) }
                } : reply);
            };
            if (forgedApplied)
            {
                await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Cancel, target: target));
                Assert.Equal(prior, ReceiptAfter(client));
                await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
            }
            else
            {
                var refusal = await client.Execute(WorkshopCommandKind.Cancel, target: target);
                Assert.Equal(refusal.Response.Sequence, ReceiptAfter(client).Sequence);
            }
            Assert.Equal(before.Read.Revision, client.Revision);
            Assert.False(pending.IsCompleted);
        }
        finally { held.TrySetResult(); }
        var original = await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Transport), original.Response.Result);
        Assert.Equal(original.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(before.Projection, Committed(client).Projection);
        var saved = await client.Execute(WorkshopCommandKind.Save);
        Assert.Equal(WorkshopCommandOutcome.Applied, saved.Response.Result.Outcome);
        Assert.Equal(before.Read.Revision.Value + 1, client.Revision.Value);
    }

    [Theory]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopCommandOutcome.Faulted, WorkshopRejection.Capacity)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopCommandOutcome.Superseded, WorkshopRejection.None)]
    public async Task ImpossibleControlOutcomeCannotOpenItsLease(WorkshopCommandKind kind, WorkshopCommandOutcome outcome, WorkshopRejection reason)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var receipt = ReceiptAfter(client);
        var target = new WorkshopCommandIdentity(receipt.Sequence, incumbent.Read.Epoch, default, incumbent.Cadence, incumbent.Projection);
        if (kind == WorkshopCommandKind.Dispose)
            transport.RewriteNextDispatch = command => command with { Epoch = new(command.Epoch.Value + 1) };
        transport.TransformNextAcknowledgement = reply =>
        {
            Assert.Equal(WorkshopCommandOutcome.Rejected, reply.Result.Outcome);
            return Encode(reply with
            {
                Result = new(outcome, reason),
                Phase = outcome == WorkshopCommandOutcome.Faulted ? WorkshopSimulationPhase.Faulted : reply.Phase
            });
        };
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(kind, target: kind == WorkshopCommandKind.Cancel ? target : null));
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.Equal(incumbent.Phase, Committed(client).Phase);
        Assert.Equal(incumbent.Read.Revision, client.Revision);
        transport.HoldNextAcknowledgement = true;
        var memory = client.Execute(WorkshopCommandKind.ObserveMemory);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
        transport.ReleaseAcknowledgement();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await memory).Response.Result.Outcome);
        var actual = await client.Execute(WorkshopCommandKind.Dispose);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), actual.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, actual.Response.Phase);
    }

    [Fact]
    public async Task StaleDisposeCannotClaimAnAppliedResult()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldPreparation = true };
        var client = transport.Client;
        var before = Committed(client);
        var receipt = ReceiptAfter(client);
        var workerCommit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.NextAnimationCommit = workerCommit;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        await workerCommit.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var installed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeTerminalIngress = response => response.Sequence == new CommandSequence(receipt.Sequence.Value + 1)
            ? installed.Task : Task.CompletedTask;
        transport.OnTerminal = actual =>
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration), actual.Result);
            Assert.NotEqual(before.Projection, actual.Projection);
            transport.OnTerminal = null;
            transport.HoldPreparation = false;
            transport.CompletePreparation();
        };
        transport.TransformNextAcknowledgement = actual => Encode(actual with
        {
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            Phase = WorkshopSimulationPhase.Disposed
        });
        try
        {
            await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Dispose));
            Assert.Equal(receipt, ReceiptAfter(client));
            Assert.NotEqual(before.Projection, Committed(client).Projection);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
        }
        finally { installed.TrySetResult(); }
        Assert.True((await reset).Applicable);
    }

    public enum ControlRefusalTiming { Running, BeforeFault, Faulted }

    [Theory]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.Capacity, ControlRefusalTiming.Running)]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.Busy, ControlRefusalTiming.BeforeFault)]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.WrongPhase, ControlRefusalTiming.BeforeFault)]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.StaleGeneration, ControlRefusalTiming.BeforeFault)]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.Capacity, ControlRefusalTiming.Faulted)]
    [InlineData(WorkshopCommandKind.Cancel, WorkshopRejection.WrongPhase, ControlRefusalTiming.Faulted)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopRejection.Busy, ControlRefusalTiming.BeforeFault)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopRejection.Capacity, ControlRefusalTiming.Running)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopRejection.WrongPhase, ControlRefusalTiming.Faulted)]
    [InlineData(WorkshopCommandKind.Dispose, WorkshopRejection.StaleGeneration, ControlRefusalTiming.Faulted)]
    public async Task ImpossibleControlRefusalKeepsItsExactLease(WorkshopCommandKind kind, WorkshopRejection forged, ControlRefusalTiming timing)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var run = await client.Execute(WorkshopCommandKind.Run);
        var incumbent = Committed(client);
        if (timing != ControlRefusalTiming.Running)
        {
            transport.CorruptNextPhysicalCandidate = bytes =>
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), incumbent.Read.Epoch.Value + 1);
            var tick = await transport.AdvanceWithHeldDelivery(Task.CompletedTask, () => { });
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), tick);
            if (timing == ControlRefusalTiming.Faulted) transport.ReleasePhysicalRead();
        }
        var view = Committed(client);
        transport.HoldNextAcknowledgement = true;
        var arrival = new TaskCompletionSource();
        transport.NextAcknowledgementArrival = arrival;
        var memory = client.Execute(WorkshopCommandKind.ObserveMemory);
        await arrival.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var runOwner = new WorkshopCommandIdentity(run.Response.Sequence, incumbent.Read.Epoch, default, incumbent.Cadence, incumbent.Projection);
        if (kind == WorkshopCommandKind.Dispose)
            transport.RewriteNextDispatch = command => command with { Projection = new(command.Projection.Value - 1) };
        transport.TransformNextAcknowledgement = actual =>
        {
            var expected = kind == WorkshopCommandKind.Cancel ? WorkshopRejection.AlreadyCommitted : WorkshopRejection.StaleGeneration;
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, expected), actual.Result);
            Assert.Equal(timing == ControlRefusalTiming.Running ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Faulted, actual.Phase);
            Assert.Equal(incumbent.Projection, actual.Projection);
            Assert.Equal(view.Read.Tick, actual.Read.Tick);
            return Encode(actual with { Result = new(WorkshopCommandOutcome.Rejected, forged) });
        };
        var prior = ReceiptAfter(client);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(kind, target: kind == WorkshopCommandKind.Cancel ? runOwner : null));
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.Equal(view.Phase, Committed(client).Phase);
        Assert.Equal(view.Read.Revision, client.Revision);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
        transport.ReleaseAcknowledgement();
        var genuine = await memory;
        var expectedMemory = timing switch
        {
            ControlRefusalTiming.Running => new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase),
            ControlRefusalTiming.BeforeFault => new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy),
            _ => new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None)
        };
        Assert.Equal(expectedMemory, genuine.Response.Result);
        Assert.Equal(genuine.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(view.Phase, Committed(client).Phase);
        if (timing == ControlRefusalTiming.BeforeFault) transport.ReleasePhysicalRead();
        if (timing != ControlRefusalTiming.Running)
            Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: runOwner);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), cancel.Response.Result);
        Assert.Equal(cancel.Response.Sequence, ReceiptAfter(client).Sequence);
        var disposed = await client.Execute(WorkshopCommandKind.Dispose);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), disposed.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, disposed.Response.Phase);
        Assert.Equal(disposed.Response.Sequence, ReceiptAfter(client).Sequence);
    }

    [Fact]
    public async Task SuccessfulPausePreparesOnlyAfterTheIncumbentTickPublishes()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(new(12), 3, 4, 0))));
        await client.Execute(WorkshopCommandKind.Run);
        var staleLoopFailure = transport.CaptureRunLoopFailure();
        var running = Committed(client);
        WorkshopResponse physical = default;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = transport.ScheduleControls.Count;
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            Assert.Equal(ScheduleTransition.Pause, transition);
            Assert.Equal(running.Projection, physical.Projection);
            Assert.Equal(physical.Read.Tick, endpoint.Read.Tick);
            Assert.Equal(physical.Read.PhysicalRevision, endpoint.Read.PhysicalRevision);
            Assert.Equal(physical.Read.Capture, endpoint.Read.Capture);
            Assert.Equal(physical.Read.Revision.Value + 1, endpoint.Read.Revision.Value);
            var capture = endpoint.Read.Capture!.Value;
            var electrical = endpoint.Read.Electrical[0];
            Assert.Equal(ElectricalEnable.Enabled, electrical.Enabled);
            var count = transport.BrowserReceiptAttempts;
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(
                endpoint with { Cadence = new(endpoint.Cadence.Value + 1) }, transition));
            foreach (var changed in new[]
            {
                endpoint.Read with { Revision = new(endpoint.Read.Revision.Value + 1) },
                endpoint.Read with { PhysicalRevision = new(endpoint.Read.PhysicalRevision.Value + 1) },
                endpoint.Read with { Capture = capture with { Time = new(capture.Time.Value - 1) } },
                endpoint.Read with { Electrical = new([electrical with { Enabled = ElectricalEnable.Disabled }]) }
            })
            {
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(endpoint with { Read = changed }, transition));
                Assert.Equal(count, transport.BrowserReceiptAttempts);
            }
        };
        var prior = ReceiptAfter(client);
        var readCount = transport.DeliveredPhysicalReads;
        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var browserControls = new List<byte[]>();
        WorkshopPhysicalPublication? packet = null;
        (byte[] Response, byte[] Sequence, bool ObservationPending, bool RequiresEarlierRead)? reservation = null;
        transport.BrowserScheduleOutput = browserControls.Add;
        transport.TerminalReservation = (response, sequence, observationPending, requiresEarlierRead) =>
        {
            Assert.Null(reservation);
            reservation = (response, sequence, observationPending, requiresEarlierRead);
        };
        transport.TransitAcknowledgement = (command, ready, bytes) =>
        {
            var actual = reservation ?? throw new InvalidOperationException("The native worker did not reserve its Pause terminal.");
            var sent = WorkshopWireFlatBuffers.DecodeCommand(command);
            Assert.Equal(WorkshopCommandKind.Pause, sent.Kind);
            Assert.Equal(client.Pending!.Value.Sequence, sent.Sequence);
            Assert.Equal(running.Session, sent.Session);
            Assert.Equal(running.Projection, sent.Projection);
            Assert.Equal(running.Cadence, sent.Cadence);
            Assert.Equal(sent.Sequence.Value, BinaryPrimitives.ReadUInt64LittleEndian(actual.Sequence));
            Assert.Equal(sent.Sequence, WorkshopWireFlatBuffers.DecodeResponse(bytes).Sequence);
            Assert.False(actual.RequiresEarlierRead);
            return WorkerHostStartupTests.ReplayRegisteredPauseEgress(packet!.Value, browserControls,
                command, ready, actual.Response, actual.Sequence, actual.ObservationPending, actual.RequiresEarlierRead);
        };
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        transport.BeforeTerminalIngress = response =>
        {
            Assert.Equal(WorkshopSimulationPhase.Paused, response.Phase);
            Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), response.Result);
            Assert.Equal(readCount + 1, transport.DeliveredPhysicalReads);
            Assert.Equal(physical.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
            Assert.Equal(physical.Read.Tick, response.Read.Tick);
            return Task.CompletedTask;
        };
        var tick = transport.AdvanceWithHeldDelivery(release.Task, () => draining.SetResult(),
            () => physical = transport.ReleasePhysicalRead(), produced => packet = produced);
        var pause = client.Execute(WorkshopCommandKind.Pause);
        var identity = client.Pending!.Value;
        try
        {
            await draining.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(tick.IsCompleted);
            Assert.Equal(controls, transport.ScheduleControls.Count);
        }
        finally { release.TrySetResult(); }
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.Equal(WorkshopCommandOutcome.Applied, (await tick.WaitAsync(timeout, cancellation)).Outcome);
        Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, pause).WaitAsync(timeout, cancellation));
        try
        {
            Assert.False(pause.IsCompleted);
            Assert.Equal(identity, client.Pending);
            Assert.Equal(prior, ReceiptAfter(client));
            Assert.Contains(identity.Sequence, transport.ProducedAcknowledgements);
            Assert.DoesNotContain(identity.Sequence, transport.CompletedAcknowledgements);
        }
        finally { transport.ReleaseAcknowledgement(); }
        transport.BeforeTerminalIngress = null;
        transport.TransitAcknowledgement = null;
        transport.BrowserScheduleOutput = null;
        transport.TerminalReservation = null;
        var result = await pause.WaitAsync(timeout, cancellation);
        Assert.True(result.Applicable);
        Assert.Equal(identity.Sequence, result.Response.Sequence);
        Assert.Equal(identity.Sequence, ReceiptAfter(client).Sequence);
        Assert.Contains(identity.Sequence, transport.CompletedAcknowledgements);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), result.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Paused, result.Response.Phase);
        Assert.Equal(running.Read.Tick.Value + 1, result.Response.Read.Tick.Value);
        Assert.Equal(physical.Read.Capture, result.Response.Read.Capture);
        var stale = new InvalidOperationException("Replaced run-loop work.");
        staleLoopFailure(stale);
        var diagnostic = Assert.Single(transport.SimulationDiagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>(),
            entry => entry.Site == FaultSite.StaleRunLoop);
        Assert.Contains(stale.Message, diagnostic.Detail, StringComparison.Ordinal);
        Assert.Empty(transport.RunTransportFailures);
        Assert.Equal(WorkshopTransportState.Ready, client.TransportState);
        Assert.True((await client.Execute(WorkshopCommandKind.Step)).Applicable);
    }

    [Fact]
    public async Task IncumbentPublicationFailureRetiresDrainingPauseBeforePrepareOrAcknowledgement()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var running = Committed(client);
        var controls = transport.ScheduleControls.Count;
        var reads = transport.DeliveredPhysicalReads;
        var acks = transport.ProducedAcknowledgements.Count;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("Physical publication refused after commit.");
        var tick = transport.AdvanceWithHeldDelivery(release.Task, () => draining.SetResult(), () => throw failure);
        var pause = client.Execute(WorkshopCommandKind.Pause);
        var sequence = client.Pending!.Value.Sequence;
        try
        {
            await draining.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(tick.IsCompleted);
        }
        finally { release.TrySetResult(); }
        var publisher = await Assert.ThrowsAsync<InvalidOperationException>(() => tick.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        var indeterminate = await Assert.ThrowsAsync<WorkshopTransportException>(() => pause.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Same(failure, publisher);
        var retirement = Assert.Single(transport.RunTransportFailures);
        Assert.Same(publisher, retirement.InnerException);
        Assert.Same(retirement, indeterminate.InnerException);
        var diagnostic = Assert.Single(transport.SimulationDiagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>(),
            entry => entry.Site == FaultSite.RunLoop);
        Assert.Contains(failure.Message, diagnostic.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(transport.SimulationDiagnostics.Snapshot(), entry => entry is WorkshopFaultDiagnostic { Site: FaultSite.StaleRunLoop });
        Assert.Equal(WorkshopTransportState.Indeterminate, indeterminate.State);
        Assert.Equal(sequence, indeterminate.Identity.Sequence);
        Assert.Equal(WorkshopSimulationPhase.Faulted, transport.SimulationPhase);
        Assert.Equal(WorkshopRejection.Transport, transport.SimulationFault);
        Assert.Equal(running.Read.Tick.Value + 1, transport.Committed.Tick.Value);
        var committed = transport.Committed;
        var formed = transport.LatestWorkerRead.Publication;
        Assert.Same(retirement, await Assert.ThrowsAsync<WorkshopPublicationException>(async () => await transport.AdvanceWithoutDelivery()));
        Assert.Equal(committed.Tick, transport.Committed.Tick);
        Assert.Equal(committed.PhysicalRevision, transport.Committed.PhysicalRevision);
        Assert.Equal(formed, transport.LatestWorkerRead.Publication);
        Assert.Equal(reads, transport.DeliveredPhysicalReads);
        Assert.Equal(acks, transport.ProducedAcknowledgements.Count);
        Assert.Equal(controls, transport.ScheduleControls.Count);
        Assert.Single(transport.RunTransportFailures);
        await client.DisposeAsync();
    }

    [Fact]
    public async Task CurrentRunScheduleFailureUsesTheSameTerminalBoundary()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(1);
        var committed = Committed(client);
        var commands = transport.ProducedAcknowledgements.Count;
        var controls = transport.ScheduleControls.Count;
        var reads = transport.DeliveredPhysicalReads;
        var cause = new InvalidOperationException("The current run cannot resolve its schedule.");
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transport.AdvanceWithRunScheduleFailure(cause).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Same(cause, failure);
        var retired = Assert.Single(transport.RunTransportFailures);
        Assert.Same(cause, retired.InnerException);
        Assert.Equal(WorkshopSimulationPhase.Faulted, transport.SimulationPhase);
        Assert.Equal(WorkshopRejection.Transport, transport.SimulationFault);
        Assert.Equal(WorkshopTransportState.Indeterminate, client.TransportState);
        Assert.Equal(committed.Read.Tick, transport.Committed.Tick);
        Assert.Equal(committed.Publication, transport.LatestWorkerRead.Publication);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Reset));
        await Assert.ThrowsAsync<WorkshopPublicationException>(async () => await transport.AdvanceWithoutDelivery());
        Assert.Single(transport.RunTransportFailures);
        Assert.Equal(commands, transport.ProducedAcknowledgements.Count);
        Assert.Equal(controls, transport.ScheduleControls.Count);
        Assert.Equal(reads, transport.DeliveredPhysicalReads);
        await client.DisposeAsync();
    }

    [Fact]
    public async Task RefusedDrainingPauseCanBeTheFirstWitnessOfAnIncumbentCommit()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var effects = new System.Collections.Concurrent.ConcurrentQueue<bool>();
        transport.OnAuthorityReservation = effects.Enqueue;
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Save)).Response.Result.Outcome);
        Assert.True(Assert.Single(effects));
        await client.Execute(WorkshopCommandKind.Run);
        transport.HoldAnimationPrepared = true;
        var incumbent = Committed(client);
        var abandoned = client.Execute(WorkshopCommandKind.Reset);
        var owed = transport.TakeAnimationPrepared();
        Assert.True(client.Pending!.Value.Revision.Value < incumbent.Read.Revision.Value);
        var cancelled = await client.CancelPending();
        Assert.Equal(WorkshopCommandOutcome.Applied, cancelled.Response.Result.Outcome);
        Assert.Equal(incumbent.Read.Revision.Value + 1, cancelled.Response.Read.Revision.Value);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await abandoned).Response.Result);
        transport.HoldAnimationPrepared = false;
        var before = Committed(client);

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tick = transport.AdvanceWithHeldDelivery(release.Task, () => draining.SetResult());
        var pause = client.Execute(WorkshopCommandKind.Pause);
        try
        {
            await draining.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(tick.IsCompleted);
            Assert.False(pause.IsCompleted);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(WorkshopCommandOutcome.Applied, (await tick).Outcome);
        var refused = await pause;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), refused.Response.Result);
        Assert.Equal(before.Projection, refused.Response.Projection);
        Assert.Equal(before.Read.Tick.Value + 1, refused.Response.Read.Tick.Value);
        Assert.Equal(before.Read.Revision.Value + 1, refused.Response.Read.Revision.Value);
        Assert.Equal(refused.Response.Sequence, ReceiptAfter(client).Sequence);
        var publication = transport.ReleasePhysicalRead();
        Assert.Equal(WorkshopResponseKind.Read, publication.Kind);
        Assert.Equal(refused.Response.Projection, publication.Projection);
        Assert.Equal(refused.Response.Read.Tick, publication.Read.Tick);
        Assert.Equal(refused.Response.Read.Revision, publication.Read.Revision);
        Assert.Equal(refused.Response.Read.PhysicalRevision, publication.Read.PhysicalRevision);
        Assert.Equal(refused.Response.Read.Capture, publication.Read.Capture);
        Assert.Equal(refused.Response.Read.Motion!.Substeps, publication.Read.Motion!.Substeps);
        owed();
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.Equal(refused.Response.Read.Revision.Value + 1, reset.Response.Read.Revision.Value);
        Assert.Equal(2, effects.Count(writes => writes));
        Assert.Equal(4, effects.Count(writes => !writes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetUsesTheExactOrderedAuthorityOfHeldSaveOrCancel(bool cancel)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var before = ReceiptAfter(client);
        Task<WorkshopDelivery> held;
        if (cancel)
        {
            transport.HoldAnimationPrepared = true;
            var abandoned = client.Execute(WorkshopCommandKind.ConfigureCadence,
                settings: WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 });
            var delayed = transport.TakeAnimationPrepared();
            transport.HoldNextAcknowledgement = true;
            held = client.CancelPending();
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await abandoned).Response.Result);
            delayed();
            transport.HoldAnimationPrepared = false;
        }
        else
        {
            transport.HoldNextAcknowledgement = true;
            held = client.Execute(WorkshopCommandKind.Save);
            Assert.Equal(before, ReceiptAfter(client));
        }
        Assert.False(held.IsCompleted);
        if (!cancel) Assert.Equal(incumbent.Read.Revision, client.Revision);
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            Assert.Equal(incumbent.Read.Revision.Value + 2, endpoint.Read.Revision.Value);
            var count = transport.ScheduleReceipts.Count;
            foreach (var revision in new[] { incumbent.Read.Revision, new AuthorityRevision(endpoint.Read.Revision.Value + 1) })
            {
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(endpoint with { Read = endpoint.Read with { Revision = revision } }, transition));
                Assert.Equal(count, transport.ScheduleReceipts.Count);
            }
        };
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.Equal(incumbent.Read.Revision.Value + 2, reset.Response.Read.Revision.Value);
        transport.ReleaseAcknowledgement();
        var predecessor = await held;
        Assert.False(predecessor.Applicable);
        Assert.Equal(WorkshopCommandOutcome.Applied, predecessor.Response.Result.Outcome);
        Assert.Equal(incumbent.Read.Revision.Value + 1, predecessor.Response.Read.Revision.Value);
        Assert.Equal(predecessor.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(reset.Response.Read, Committed(client).Read);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetCannotBorrowAuthorityFromInvalidOrRejectedHeldReply(bool malformed)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var receipt = ReceiptAfter(client);
        transport.HoldNextAcknowledgement = true;
        transport.TransformNextAcknowledgement = response => Encode(malformed
            ? response with { Sequence = new(response.Sequence.Value + 1) }
            : response);
        var reply = client.Execute(WorkshopCommandKind.Resume);
        Assert.Equal(receipt, ReceiptAfter(client));
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            Assert.Equal(incumbent.Read.Revision.Value + 1, endpoint.Read.Revision.Value);
            var count = transport.ScheduleReceipts.Count;
            var forged = endpoint with { Read = endpoint.Read with { Revision = new(endpoint.Read.Revision.Value + 1) } };
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(forged, transition));
            Assert.Equal(count, transport.ScheduleReceipts.Count);
            Assert.Equal(incumbent, Committed(client));
        };
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.False(reply.IsCompleted);
        transport.ReleaseAcknowledgement();
        if (malformed)
            await Assert.ThrowsAsync<ArgumentException>(() => reply);
        else
        {
            var retained = await reply;
            Assert.Equal(WorkshopRejection.WrongPhase, retained.Response.Result.Reason);
            Assert.False(retained.Applicable);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForgedWriterOrStoppedResetAcknowledgementCannotAdvanceAuthority(bool cancel)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var current = Committed(client);
        var before = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => Encode(response with
        {
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            Read = response.Read with { Revision = new(response.Read.Revision.Value + 1ul) }
        });
        if (cancel)
        {
            var obsolete = new WorkshopCommandIdentity(new(1), current.Read.Epoch, default, current.Cadence, current.Projection);
            transport.HoldNextAcknowledgement = true;
            var forged = client.Execute(WorkshopCommandKind.Cancel, target: obsolete);
            Assert.Equal(before, ReceiptAfter(client));
            Assert.Equal(current, Committed(client));
            var reset = await client.Execute(WorkshopCommandKind.Reset);
            Assert.True(reset.Applicable);
            Assert.Equal(current.Read.Revision.Value + 1, reset.Response.Read.Revision.Value);
            Assert.False(forged.IsCompleted);
            transport.ReleaseAcknowledgement();
            await Assert.ThrowsAsync<ArgumentException>(() => forged);
            Assert.Equal(reset.Response.Sequence, ReceiptAfter(client).Sequence);
            return;
        }

        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Reset));
        Assert.Equal(before, ReceiptAfter(client));
        var installed = Committed(client);
        Assert.Equal(current.Read.Revision.Value + 1, installed.Read.Revision.Value);
        var valid = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(valid.Applicable);
        Assert.Equal(installed.Read.Revision.Value + 1, valid.Response.Read.Revision.Value);
    }


    public enum AbortDefect { WrongCadence, NoneReason, CapacityReason, Reserved }

    [Theory]
    [InlineData(AbortDefect.WrongCadence)]
    [InlineData(AbortDefect.NoneReason)]
    [InlineData(AbortDefect.CapacityReason)]
    [InlineData(AbortDefect.Reserved)]
    public async Task AppliedCancelCannotCreditAuthorityBeforeItsLivePrepareAborts(AbortDefect defect)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { HoldAnimationPrepared = true };
        var client = transport.Client;
        var incumbent = Committed(client);
        var originalReceipt = ReceiptAfter(client);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var target = client.Pending!.Value;
        var delayed = transport.TakeAnimationPrepared();
        var prepared = Assert.Single(transport.ScheduleControls, header => header.Kind == ScheduleControlKind.Prepare &&
            header.Recipient == WorkshopRuntimeRole.Browser && header.Projection != incumbent.Projection &&
            header.Projection.Value > incumbent.Projection.Value);
        var malformed = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.AbortBytes];
        var cadence = defect == AbortDefect.WrongCadence ? new CadenceRevision(prepared.Revision.Value + 1) : prepared.Revision;
        var reason = defect switch
        {
            AbortDefect.NoneReason => WorkshopRejection.None,
            AbortDefect.CapacityReason => WorkshopRejection.Capacity,
            _ => WorkshopRejection.Transport
        };
        WorkshopScheduleWire.WriteHeader(prepared with { Kind = ScheduleControlKind.Abort, Revision = cadence },
            malformed.AsSpan(0, WorkshopScheduleWire.HeaderBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(WorkshopScheduleWire.HeaderBytes), (uint)reason);
        if (defect == AbortDefect.Reserved) malformed[^1] = 1;
        var attempts = transport.BrowserReceiptAttempts;
        Assert.Throws<ArgumentException>(() => transport.DeliverScheduleControl(malformed));
        Assert.Equal(attempts, transport.BrowserReceiptAttempts);
        Assert.Equal(incumbent.Projection, Committed(client).Projection);
        Assert.Equal(originalReceipt, ReceiptAfter(client));
        // The producer receives an unmatched target, so its actual reply supplies the current owner without sending Abort.
        transport.RewriteNextDispatch = command => command with { Target = target with { Revision = new(1) } };
        transport.TransformNextAcknowledgement = ForgeAppliedCancel;
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Cancel, target: target));
        Assert.Equal(originalReceipt, ReceiptAfter(client));
        Assert.Equal(incumbent.Read.Revision, client.Revision);
        Assert.DoesNotContain(transport.ScheduleControls, control => control.Kind == ScheduleControlKind.Abort &&
            control.Projection == prepared.Projection);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));

        transport.HoldAnimationPrepared = false;
        delayed();
        var installed = await reset;
        Assert.True(installed.Applicable);
        Assert.Equal(target.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(incumbent.Read.Revision.Value + 1, installed.Response.Read.Revision.Value);
        Assert.Equal(prepared.Projection, installed.Response.Projection);
    }

    [Fact]
    public async Task AppliedCancelCannotTargetALaterLease()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var original = ReceiptAfter(client);
        var newer = new WorkshopCommandIdentity(new(original.Sequence.Value + 2), incumbent.Read.Epoch, default,
            incumbent.Cadence, incumbent.Projection);
        var terminal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeTerminalIngress = _ => terminal.Task;
        transport.TransformNextAcknowledgement = ForgeAppliedCancel;
        var cancel = client.Execute(WorkshopCommandKind.Cancel, target: newer);
        transport.BeforeTerminalIngress = null;
        transport.HoldNextDispatch = true;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        Assert.Equal(newer, client.Pending!.Value);
        terminal.SetResult();
        await Assert.ThrowsAsync<ArgumentException>(() => cancel);
        Assert.Equal(original, ReceiptAfter(client));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseDispatch();
        var installed = await reset;
        Assert.True(installed.Applicable);
        Assert.Equal(newer.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(incumbent.Read.Revision.Value + 1, installed.Response.Read.Revision.Value);
    }

    private static byte[] ForgeAppliedCancel(WorkshopResponse actual)
    {
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), actual.Result);
        return Encode(actual with
        {
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            Read = actual.Read with { Revision = new(actual.Read.Revision.Value + 1) }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GenuineCancelBeforeOrAfterPrepareDisqualifiesTheOriginalInstallation(bool prepared)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var delayStart = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkshopResponse candidate = default;
        transport.BeforeWorkerPrepared = endpoint =>
        {
            candidate = endpoint;
            return prepared ? ValueTask.CompletedTask : new(delayStart.Task);
        };
        transport.HoldAnimationPrepared = prepared;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var target = client.Pending!.Value;
        var delayedPrepare = prepared ? transport.TakeAnimationPrepared() : null;
        var cancelArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowCancel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeTerminalIngress = response =>
        {
            if (response.Sequence == target.Sequence) return terminal.Task;
            cancelArrived.SetResult();
            return allowCancel.Task;
        };
        var pendingCancel = client.Execute(WorkshopCommandKind.Cancel, target: target);
        try
        {
            await cancelArrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(pendingCancel.IsCompleted);
            Assert.False(reset.IsCompleted);
            Assert.Equal(incumbent.Read.Revision, client.Revision);
            if (prepared)
            {
                Assert.Contains(transport.ScheduleControls, header => header.Kind == ScheduleControlKind.Abort &&
                    header.Projection == candidate.Projection && header.Recipient == WorkshopRuntimeRole.Browser);
                RejectReplay(candidate);
                RejectReplay(candidate with { Projection = new(ulong.MaxValue) });
            }
        }
        finally { allowCancel.TrySetResult(); }
        var cancellation = await pendingCancel;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancellation.Response.Result);
        Assert.Equal(new AuthorityRevision(incumbent.Read.Revision.Value + 1), client.Revision);
        Assert.Equal(prepared, transport.ScheduleControls.Any(header => header.Kind == ScheduleControlKind.Abort &&
            header.Projection == candidate.Projection && header.Recipient == WorkshopRuntimeRole.Browser));
        var cancelReceipt = ReceiptAfter(client);
        Assert.Equal(cancellation.Response.Sequence, cancelReceipt.Sequence);
        Assert.False(reset.IsCompleted);

        var replay = candidate with { Read = candidate.Read with { Revision = new(client.Revision.Value + 1) } };
        RejectReplay(replay);
        Assert.Equal(cancelReceipt, ReceiptAfter(client));

        transport.BeforeWorkerPrepared = null;
        transport.BeforeTerminalIngress = null;
        terminal.SetResult();
        delayStart.SetResult();
        if (prepared) delayedPrepare!();
        transport.HoldAnimationPrepared = false;
        var cancelled = await reset.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(target.Sequence, cancelled.Response.Sequence);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), cancelled.Response.Result);
        Assert.Equal(target.Sequence, ReceiptAfter(client).Sequence);
        var fresh = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(fresh.Applicable);
        Assert.True(fresh.Response.Projection.Value > candidate.Projection.Value);

        void RejectReplay(WorkshopResponse replayed)
        {
            var count = transport.BrowserReceiptAttempts;
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(replayed, ScheduleTransition.Reset));
            var commit = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
            var installed = transport.Schedule;
            var proposed = WorkshopScheduleRules.Create(installed.Settings, replayed.Cadence, replayed.MasterGeneration,
                installed.MasterNativeOrigin, installed.InstalledAt, installed.PriorAnimationApplied, installed.PriorPresentationApplied,
                new(replayed.Read.Epoch, replayed.Projection, default, installed.InstalledAt, WorldPlayback.Building));
            var header = new ScheduleControlHeader(ScheduleControlKind.Commit, replayed.Session, replayed.MasterGeneration,
                replayed.Cadence, replayed.Projection, WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser);
            WorkshopScheduleWire.WriteCommit(header, proposed, commit);
            Assert.Throws<ArgumentException>(() => transport.DeliverScheduleControl(commit));
            Assert.Equal(count, transport.BrowserReceiptAttempts);
            Assert.Equal(incumbent.Projection, Committed(client).Projection);
        }
    }

    [Fact]
    public async Task HeldSaveMakesTheOriginalExactRunPrepareStale()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var incumbent = Committed(client);
        var prior = ReceiptAfter(client);
        var arrival = new TaskCompletionSource();
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        var save = client.Execute(WorkshopCommandKind.Save);
        await arrival.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(incumbent.Read.Revision, client.Revision);
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.False(save.IsCompleted);
        transport.HoldNextDispatch = true;
        var run = client.Execute(WorkshopCommandKind.Run);
        var stale = client.Pending!.Value;
        Assert.Equal(incumbent.Read.Revision, stale.Revision);
        var candidate = incumbent with
        {
            Sequence = stale.Sequence, Projection = new(incumbent.Projection.Value + 1),
            Phase = WorkshopSimulationPhase.Running, Scene = transport.InstalledScene,
            Read = incumbent.Read with { Revision = new(incumbent.Read.Revision.Value + 2) }
        };
        var count = transport.BrowserReceiptAttempts;
        Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(candidate, ScheduleTransition.Run));
        Assert.Equal(count, transport.BrowserReceiptAttempts);
        Assert.Equal(incumbent.Projection, Committed(client).Projection);
        transport.ReleaseDispatch();
        var refused = await run;
        Assert.Equal(stale.Sequence, refused.Response.Sequence);
        Assert.Equal(WorkshopRejection.StaleGeneration, refused.Response.Result.Reason);
        transport.ReleaseAcknowledgement();
        var saved = await save;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), saved.Response.Result);
        Assert.Equal(saved.Response.Sequence, ReceiptAfter(client).Sequence);
        var current = await client.Execute(WorkshopCommandKind.Run);
        Assert.True(current.Applicable);
        Assert.Equal(candidate.Read.Revision, current.Response.Read.Revision);
        Assert.Equal(count + 2, transport.BrowserReceiptAttempts);
    }

    [Fact]
    public async Task AlreadyArrivedTargetCannotGiveAppliedCancelAnAuthorityCredit()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var incumbent = Committed(client);
        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        var target = client.Execute(WorkshopCommandKind.ConfigureCadence, settings: WorkshopCadenceSettings.Default());
        await arrival.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var targetIdentity = client.Pending!.Value;
        var settled = await client.Execute(WorkshopCommandKind.Cancel, target: targetIdentity);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), settled.Response.Result);
        Assert.Equal(settled.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.False(target.IsCompleted);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(WorkshopRejection.AlreadyCommitted, actual.Result.Reason);
            return Encode(actual with
            {
                Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                Read = actual.Read with { Revision = new(actual.Read.Revision.Value + 1) }
            });
        };
        var prior = ReceiptAfter(client);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Cancel, target: targetIdentity));
        Assert.Equal(prior, ReceiptAfter(client));
        Assert.Equal(incumbent.Read.Revision, client.Revision);
        transport.ReleaseAcknowledgement();
        var refused = await target.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(targetIdentity.Sequence, refused.Response.Sequence);
        Assert.Equal(WorkshopRejection.WrongPhase, refused.Response.Result.Reason);
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.Equal(incumbent.Read.Revision.Value + 1, reset.Response.Read.Revision.Value);
    }

    [Fact]
    public async Task HeldPauseAcknowledgementCannotClearAFaultThatFollowsItsArrival()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        transport.HoldNextAcknowledgement = true;
        var pause = client.Execute(WorkshopCommandKind.Pause);
        Assert.False(pause.IsCompleted);
        var paused = Committed(client);
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), paused.Read.Epoch.Value + 1);
        var step = await client.Execute(WorkshopCommandKind.Step);
        var fault = Committed(client);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), step.Response.Result);
        Assert.Equal(WorkshopResponseKind.Acknowledgement, fault.Kind);
        Assert.Equal(paused.Read, fault.Read);
        transport.ReleaseAcknowledgement();
        var held = await pause;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), held.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Paused, held.Response.Phase);
        Assert.False(held.Applicable);
        Assert.Equal(held.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(fault, Committed(client));
        var memory = await client.QueryMemory();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), memory.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
    }

    [Fact]
    public async Task RelabelledMemoryAfterFaultCannotPublishPaused()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), client.Epoch.Value + 1);
        var step = await client.Execute(WorkshopCommandKind.Step);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), step.Response.Result);
        var fault = Committed(client);
        var previous = ReceiptAfter(client);
        transport.TransformNextAcknowledgement = response => Encode(response with { Phase = WorkshopSimulationPhase.Paused });
        await Assert.ThrowsAsync<ArgumentException>(() => client.QueryMemory());
        Assert.Equal(fault, Committed(client));
        Assert.Equal(previous, ReceiptAfter(client));
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), (await client.QueryMemory()).Result);
    }

    public enum InvalidRunningResult { SaveApplied, MemoryApplied, RejectedWithoutReason }

    [Theory]
    [InlineData(InvalidRunningResult.SaveApplied)]
    [InlineData(InvalidRunningResult.MemoryApplied)]
    [InlineData(InvalidRunningResult.RejectedWithoutReason)]
    public async Task IncompatibleRunningAcknowledgementsKeepTheirLease(InvalidRunningResult invalid)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        var before = Committed(client);
        var receipt = ReceiptAfter(client);
        var actual = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase);
        transport.TransformNextAcknowledgement = response =>
        {
            Assert.Equal(actual, response.Result);
            return Encode(invalid switch
            {
                InvalidRunningResult.SaveApplied => response with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) },
                InvalidRunningResult.MemoryApplied => response with
                {
                    Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                    Memory = new WorkshopMemoryMeasurement(1, 1, 0, 1, 0, 0, 0, 0)
                },
                _ => response with { Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.None) }
            });
        };
        var kind = invalid == InvalidRunningResult.MemoryApplied ? WorkshopCommandKind.ObserveMemory : WorkshopCommandKind.Save;
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(kind));
        Assert.Equal(before, Committed(client));
        Assert.Equal(receipt, ReceiptAfter(client));
        transport.HoldNextAcknowledgement = true;
        var occupied = client.Execute(WorkshopCommandKind.Save);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseAcknowledgement();
        Assert.Equal(actual, (await occupied).Response.Result);
    }

    [Fact]
    public async Task ObsoleteCancelCompletesItsOwnLeaseWhileResetPrepares()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var run = (await client.Execute(WorkshopCommandKind.Run)).Response;
        var obsolete = new WorkshopCommandIdentity(run.Sequence, run.Read.Epoch, run.Read.Revision, run.Cadence, run.Projection);
        var hold = new TaskCompletionSource();
        transport.AfterRecipientPrepared = endpoint =>
        {
            Assert.Contains(transport.ScheduleReceipts, receipt => receipt.Kind == ScheduleControlKind.Prepared && receipt.Projection == endpoint.Projection);
            return new(hold.Task);
        };
        var reset = client.Execute(WorkshopCommandKind.Reset);
        try
        {
            var cancel = await client.Execute(WorkshopCommandKind.Cancel, target: obsolete);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), cancel.Response.Result);
            Assert.Equal(WorkshopSimulationPhase.Resetting, cancel.Response.Phase);
            Assert.False(cancel.Applicable);
            Assert.Equal(cancel.Response.Sequence, ReceiptAfter(client).Sequence);
            Assert.Equal(run.Projection, Committed(client).Projection);
            Assert.False(reset.IsCompleted);
            var reuse = await client.Execute(WorkshopCommandKind.Save);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), reuse.Response.Result);
            Assert.Equal(cancel.Response.Sequence.Value + 1, reuse.Response.Sequence.Value);
        }
        finally { hold.SetResult(); }
        Assert.True((await reset).Applicable);
    }

    [Fact]
    public async Task ActualStepFaultAndDisposalRetainTheirTerminalResults()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await client.Execute(WorkshopCommandKind.Pause);
        transport.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), client.Epoch.Value + 1);
        var failed = await client.Execute(WorkshopCommandKind.Step);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), failed.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        var memory = await client.QueryMemory();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), memory.Result);
        Assert.NotNull(memory.Observation);
        Assert.Equal(WorkshopCommandKind.ObserveMemory, ReceiptAfter(client).Kind);
        var hold = new TaskCompletionSource();
        transport.BeforeWorkerPrepared = _ => new(hold.Task);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var cancel = await client.CancelPending();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancel.Response.Result);
        Assert.True(cancel.Applicable);
        Assert.Equal(WorkshopSimulationPhase.Faulted, cancel.Response.Phase);
        Assert.Equal(cancel.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Equal(WorkshopSimulationPhase.Faulted, Committed(client).Phase);
        hold.SetResult();
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await reset).Response.Result.Outcome);
        var disposed = await client.Execute(WorkshopCommandKind.Dispose);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), disposed.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, disposed.Response.Phase);
        Assert.False(disposed.Applicable);
    }

    [Fact]
    public async Task PausedStepPrepareRefusesAnExactPauseImpostor()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        using var source = new WorkshopActivationAnimationTests.NativeClient();
        await source.Client.Execute(WorkshopCommandKind.Run);
        var skipped = await source.AdvanceWithoutDelivery(2);
        await client.Execute(WorkshopCommandKind.Run);
        await client.Execute(WorkshopCommandKind.Pause);
        var paused = Committed(client).Read;
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            var count = transport.ScheduleReceipts.Count;
            var alternatives = new[]
            {
                endpoint with { Phase = WorkshopSimulationPhase.Completed },
                endpoint with { Sequence = new(endpoint.Sequence.Value + 1) },
                endpoint with { Read = endpoint.Read with { Revision = new(endpoint.Read.Revision.Value - 1) } },
                endpoint with { Read = endpoint.Read with { Revision = new(endpoint.Read.Revision.Value + 1) } },
                endpoint with { Read = endpoint.Read with { PhysicalRevision = new(endpoint.Read.PhysicalRevision.Value + 1) } },
                endpoint with { Read = endpoint.Read with { Capture = paused.Capture!.Value with
                    { Time = new(paused.Capture.Value.Time.Value - 1) } } },
                endpoint with { Read = paused, SourcePulse = new(paused.Tick.Value) },
                endpoint with { Read = skipped, SourcePulse = new(skipped.Tick.Value) }
            };
            foreach (var candidate in alternatives)
            {
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(candidate, transition));
                Assert.Equal(count, transport.ScheduleReceipts.Count);
            }
        };
        transport.BeforeNextPrepare = payload =>
        {
            var count = transport.ScheduleReceipts.Count;
            var altered = payload.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(altered.AsSpan(WorkshopScheduleWire.HeaderBytes + 48), (uint)ScheduleTransition.Pause);
            Assert.Throws<ArgumentException>(() => transport.DeliverScheduleControl(altered));
            Assert.Equal(count, transport.ScheduleReceipts.Count);
        };
        var step = await client.Execute(WorkshopCommandKind.Step);
        Assert.True(step.Applicable);
        Assert.Equal(WorkshopSimulationPhase.Paused, step.Response.Phase);
        Assert.Contains(transport.ScheduleReceipts, header => header.Kind == ScheduleControlKind.Prepared && header.Projection == step.Response.Projection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedStepKeepsItsCommandAndPresentedBarrier(bool presentationFirst)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var trace = transport.EnableTrace();
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(checked((int)settings.RunTickLimit - 1));
        await client.Execute(WorkshopCommandKind.Pause);
        transport.Recalibrate();
        WorkshopResponse prepared = default;
        transport.BeforePrepareEndpoint = (candidate, transition) =>
        {
            Assert.Equal(ScheduleTransition.Step, transition);
            prepared = candidate;
        };
        transport.ManualPresentation = true;
        transport.HoldPreparation = true;
        transport.HoldAnimationApplied = true;
        transport.HoldAnimationPrepared = true;
        var commit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.NextAnimationCommit = commit;
        var step = client.Execute(WorkshopCommandKind.Step);
        Assert.False(step.IsCompleted);
        Assert.Equal(WorkshopSimulationPhase.Completed, prepared.Phase);
        Assert.Equal(new SimulationTick(settings.RunTickLimit), prepared.Read.Tick);
        Assert.DoesNotContain(transport.ScheduleControls, control => control.Projection == prepared.Projection && control.Kind == ScheduleControlKind.Commit);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(prepared));
        transport.ReleaseAnimationPrepared();
        Assert.Same(commit.Task, await Task.WhenAny(commit.Task, step));
        Assert.Throws<ArgumentException>(() => transport.SendPresented(prepared));

        transport.CompletePreparation();
        var endpoint = Committed(client);
        Assert.Equal(prepared.Read.Capture, endpoint.Read.Capture);
        Assert.Equal(prepared.Sequence, endpoint.Sequence);
        var receipts = transport.ScheduleReceipts.Where(receipt => receipt.Projection == prepared.Projection).ToArray();
        Assert.Equal(2, receipts.Count(receipt => receipt.Kind == ScheduleControlKind.Prepared));
        Assert.Equal(WorkshopRuntimeRole.Browser, Assert.Single(receipts, receipt => receipt.Kind == ScheduleControlKind.Applied).Sender);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(prepared, wrongProjection: true));
        if (!presentationFirst) transport.ReleaseAnimationApplied();
        var schedule = transport.Schedule;
        var first = RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.PresentationRate, schedule.FirstPresentation);
        transport.Frame();
        Assert.True(first.Value <= transport.NativeNow().Value);
        var next = RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.PresentationRate, new(schedule.FirstPresentation.Value + 1));
        Assert.True(first.Value + 1 < next.Value);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(prepared, timestamp: first.Value - 1));
        Assert.Throws<ArgumentException>(() => transport.SendPresented(prepared, timestamp: first.Value + 1));
        if (presentationFirst) AssertPresentedOnce(transport, endpoint);

        Assert.False(step.IsCompleted);
        Assert.DoesNotContain(prepared.Sequence, transport.ProducedAcknowledgements);
        Assert.False(trace.CanFlush(WorkshopSimulationPhase.Completed));
        if (presentationFirst) transport.ReleaseAnimationApplied();
        else AssertPresentedOnce(transport, endpoint);

        var accepted = await step;
        Assert.True(trace.CanFlush(WorkshopSimulationPhase.Completed));
        trace.Flush(WorkshopSimulationPhase.Completed);
        var seal = Assert.Single(trace.Diagnostics.Snapshot().OfType<WorkshopCaptureDiagnostic>(),
            value => value.Kind == WorkshopCaptureKind.Pose && value.Stage == WorkshopCaptureStage.End);
        Assert.Equal(TraceEnd.Complete, seal.End);
        Assert.Equal(checked((int)settings.RunTickLimit + 1), seal.Count);
        Assert.Equal(WorkshopCommandOutcome.Applied, accepted.Response.Result.Outcome);
        Assert.Equal(WorkshopSimulationPhase.Completed, accepted.Response.Phase);
        Assert.Equal(endpoint.Sequence, accepted.Response.Sequence);
        Assert.Equal(accepted.Response.Sequence, ReceiptAfter(client).Sequence);
    }

    [Fact]
    public async Task InjectedStepAcknowledgementBeforePresentedRetainsItsLease()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await client.Execute(WorkshopCommandKind.Pause);
        transport.ManualPresentation = true;
        transport.HoldInjectedAcknowledgement();
        var before = ReceiptAfter(client);
        var step = client.Execute(WorkshopCommandKind.Step);
        var endpoint = Committed(client);
        transport.InjectAcknowledgement(endpoint with { Scene = null });
        await Assert.ThrowsAsync<ArgumentException>(() => step);
        Assert.Equal(before, ReceiptAfter(client));
        Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
        AssertPresentedOnce(transport, endpoint);
        Assert.Equal(endpoint.Sequence, (await transport.InjectedDispatch).Sequence);
        transport.HoldNextAcknowledgement = true;
        var occupied = client.Execute(WorkshopCommandKind.Save);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Execute(WorkshopCommandKind.Save));
        transport.ReleaseAcknowledgement();
        Assert.Equal(WorkshopRejection.WrongPhase, (await occupied).Response.Result.Reason);
    }

    [Fact]
    public async Task DisposedRunOwesOnlyItsUnreceivedApplied()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.HoldAnimationApplied = true;
        var run = client.Execute(WorkshopCommandKind.Run);
        var incumbent = Committed(client);
        var animation = Assert.Single(transport.ScheduleControls, header => header.Recipient == WorkshopRuntimeRole.Animation &&
            header.Kind == ScheduleControlKind.Commit && header.Projection == incumbent.Projection);
        var disposed = await client.Execute(WorkshopCommandKind.Dispose);
        await Assert.ThrowsAsync<WorkshopTransportException>(() => run);
        Assert.Equal(WorkshopSimulationPhase.Disposed, disposed.Response.Phase);
        transport.Frame();
        var schedule = transport.Schedule;
        var eligible = RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.PresentationRate, schedule.FirstPresentation);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(incumbent, timestamp: eligible.Value));
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(animation with { Recipient = WorkshopRuntimeRole.Browser }, ScheduleControlKind.Applied));
        transport.ReleaseAnimationApplied();
        Assert.Throws<ArgumentException>(() => transport.SendReceipt(animation, ScheduleControlKind.Applied));
        Assert.Equal(disposed.Response.Sequence, ReceiptAfter(client).Sequence);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposalAfterStepCommitRetiresWithoutAbort(bool oldOwnerFirst)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await client.Execute(WorkshopCommandKind.Run);
        await client.Execute(WorkshopCommandKind.Pause);
        transport.ManualPresentation = true;
        transport.HoldAnimationApplied = true;
        transport.HoldPreparation = oldOwnerFirst;
        var old = Committed(client);
        var workerCommit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.NextAnimationCommit = workerCommit;
        var step = client.Execute(WorkshopCommandKind.Step);
        await workerCommit.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var committed = Committed(client);
        if (oldOwnerFirst)
        {
            Assert.Equal(old.Projection, Committed(client).Projection);
            transport.OnTerminal = actual =>
            {
                Assert.Equal(WorkshopRejection.StaleGeneration, actual.Result.Reason);
                Assert.Equal(WorkshopSimulationPhase.Paused, actual.Phase);
                Assert.NotEqual(old.Projection, actual.Projection);
                transport.OnTerminal = null;
                transport.HoldPreparation = false;
                transport.CompletePreparation();
                committed = Committed(client);
            };
            var obsolete = await client.Execute(WorkshopCommandKind.Dispose);
            Assert.Equal(WorkshopRejection.StaleGeneration, obsolete.Response.Result.Reason);
            Assert.Equal(committed.Projection, obsolete.Response.Projection);
            Assert.Equal(obsolete.Response.Sequence, ReceiptAfter(client).Sequence);
            Assert.DoesNotContain(transport.ScheduleReceipts, receipt => receipt.Projection == committed.Projection &&
                receipt.Kind == ScheduleControlKind.Presented);
        }
        Assert.False(step.IsCompleted);
        Assert.Contains(transport.ScheduleReceipts, receipt => receipt.Projection == committed.Projection &&
            receipt is { Kind: ScheduleControlKind.Applied, Sender: WorkshopRuntimeRole.Browser });
        transport.HoldNextAcknowledgement = true;
        var disposing = client.Execute(WorkshopCommandKind.Dispose);
        var indeterminate = await Assert.ThrowsAsync<WorkshopTransportException>(() => step);
        Assert.IsType<WorkshopDispatchRetiredException>(indeterminate.InnerException);
        Assert.Equal(committed.Sequence, indeterminate.Identity.Sequence);

        // Both late receipts belong to the installed Step and must leave the held Dispose reply intact.
        transport.ReleaseAnimationApplied();
        var schedule = transport.Schedule;
        var first = RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.PresentationRate, schedule.FirstPresentation);
        transport.Frame();
        Assert.True(transport.NativeNow().Value >= first.Value + 1);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(committed, timestamp: first.Value + 1));
        AssertPresentedOnce(transport, committed);
        Assert.Throws<ArgumentException>(() => transport.SendPresented(committed, timestamp: first.Value));
        Assert.False(disposing.IsCompleted);
        transport.ReleaseAcknowledgement();
        var disposed = await disposing;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), disposed.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, disposed.Response.Phase);
        Assert.Equal(committed.Sequence.Value + (oldOwnerFirst ? 2ul : 1ul), disposed.Response.Sequence.Value);
        Assert.Equal(disposed.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Contains(disposed.Response.Sequence, transport.ProducedAcknowledgements);
        Assert.DoesNotContain(committed.Sequence, transport.ProducedAcknowledgements);
        Assert.DoesNotContain(transport.ScheduleControls, control => control.Projection == committed.Projection && control.Kind == ScheduleControlKind.Abort);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ResetOwnsTheConflictingCommandGuardUntilTerminalArrival(bool relabel, bool presentedLocally)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient { ManualPresentation = true };
        var client = transport.Client;
        var prior = ReceiptAfter(client);
        var pending = client.Execute(WorkshopCommandKind.Reset);
        var endpoint = Committed(client);
        Assert.Equal(WorkshopSimulationPhase.Building, endpoint.Phase);
        Assert.Contains(transport.ScheduleReceipts, control => control.Kind == ScheduleControlKind.Applied &&
            control.Projection == endpoint.Projection);
        Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
        Assert.False(pending.IsCompleted);

        Action? deliverPresented = null;
        if (presentedLocally)
        {
            transport.BeforeBrowserPresentedReceipt = deliver => deliverPresented = deliver;
            transport.Frame();
            Assert.True(client.TryPresent(transport.FrameNumber, out var sample));
            Assert.Equal(endpoint.Read.Capture, sample.FeedbackCapture);
            client.RecordPresentation(sample, true, default);
            Assert.NotNull(deliverPresented);
            Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
        }

        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), actual.Result);
            Assert.Equal(endpoint.Read.Capture, actual.Read.Capture);
            return Encode(relabel ? actual with { Phase = WorkshopSimulationPhase.Faulted,
                Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead) } : actual);
        };
        var neighbor = client.Execute(WorkshopCommandKind.Reset);
        if (relabel)
        {
            var error = await Assert.ThrowsAsync<ArgumentException>(() => neighbor);
            Assert.Equal("Faulted acknowledgement cannot be produced by this command.", error.Message);
            Assert.Equal(prior, ReceiptAfter(client));
            Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
        }
        else
        {
            var busy = await neighbor;
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busy.Response.Result);
            Assert.Equal(busy.Response.Sequence, ReceiptAfter(client).Sequence);
            Assert.Contains(busy.Response.Sequence, transport.CompletedAcknowledgements);
        }
        Assert.Equal(endpoint.Projection, Committed(client).Projection);
        Assert.Equal(endpoint.Read.Capture, Committed(client).Read.Capture);
        Assert.False(pending.IsCompleted);
        if (deliverPresented is null) AssertPresentedOnce(transport, endpoint);
        else deliverPresented();
        var reset = await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Single(transport.ScheduleReceipts, receipt => receipt.Kind == ScheduleControlKind.Presented &&
            receipt.Projection == endpoint.Projection);
        Assert.True(reset.Applicable);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), reset.Response.Result);
        Assert.Equal(endpoint.Sequence, reset.Response.Sequence);
        Assert.Equal(endpoint.Sequence, ReceiptAfter(client).Sequence);
        Assert.Contains(endpoint.Sequence, transport.CompletedAcknowledgements);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task SameReadAcknowledgementAfterClockChangeKeepsResetPresented(bool presentedBeforeAcknowledgement, bool reseedBeforePresentation)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient
        {
            HoldNextAcknowledgement = true,
            ManualPresentation = true
        };
        var client = transport.Client;
        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var endpoint = Committed(client);
        Assert.True(client.TryRead(out _));
        Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
        if (presentedBeforeAcknowledgement)
        {
            transport.NextAcknowledgementArrival = arrival;
            var before = AssertPresentedOnce(transport, endpoint);
            Assert.NotNull(before.Evidence.Before?.Mapped);
            Assert.NotNull(before.DisplayWall);
        }
        transport.Recalibrate();
        Assert.Contains(client.Diagnostics.Snapshot(), record => record is ClockRecalibrationDiagnostic);
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(AsRead(endpoint)));
        Assert.False(client.TryRead(out _));
        if (!presentedBeforeAcknowledgement)
        {
            Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
            if (reseedBeforePresentation)
            {
                var neighbor = await client.Execute(WorkshopCommandKind.ObserveMemory);
                Assert.True(neighbor.Applicable);
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), neighbor.Response.Result);
                Assert.Equal(endpoint.Read.Capture, neighbor.Response.Read.Capture);
                Assert.Equal(endpoint.Read.Tick, neighbor.Response.Read.Tick);
                Assert.Equal(neighbor.Response.Sequence, ReceiptAfter(client).Sequence);
                Assert.Contains(neighbor.Response.Sequence, transport.CompletedAcknowledgements);
                Assert.DoesNotContain(endpoint.Sequence, transport.ProducedAcknowledgements);
                Assert.DoesNotContain(transport.ScheduleReceipts, receipt => receipt.Projection == endpoint.Projection &&
                    receipt.Kind == ScheduleControlKind.Presented);
                Assert.True(client.TryRead(out var repeated));
                Assert.Equal(neighbor.Response.Result, repeated.Result);
            }
            transport.NextAcknowledgementArrival = arrival;
            var remapped = AssertPresentedOnce(transport, endpoint);
            Assert.Null(remapped.Evidence.Before?.Mapped);
            Assert.Null(remapped.DisplayWall);
            if (reseedBeforePresentation)
                Assert.Null(remapped.Evidence.Latest?.Mapped);
            else
                Assert.NotNull(remapped.Evidence.Latest?.Mapped);
        }
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, reset).WaitAsync(timeout, cancellation));
        transport.ReleaseAcknowledgement();
        var completed = await reset.WaitAsync(timeout, cancellation);
        Assert.Equal(endpoint.Sequence, completed.Response.Sequence);
        Assert.Equal(endpoint.Read, completed.Response.Read);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), completed.Response.Result);
        Assert.True(completed.Applicable);
        Assert.Equal(completed.Response.Sequence, ReceiptAfter(client).Sequence);
        if (!reseedBeforePresentation)
            Assert.False(client.TryRead(out _), "The same ACK does not seed a second read.");
        else
        {
            Assert.True(client.TryRead(out var restored));
            Assert.Equal(endpoint.Read.Capture, restored.Read.Capture);
            Assert.Equal(completed.Response.Result, restored.Result);
        }
        transport.Frame();
        Assert.False(client.TryPresent(transport.FrameNumber, out var after));
        if (presentedBeforeAcknowledgement)
        {
            Assert.Equal(0UL, after.Evidence.DisplayEpoch);
            Assert.Null(after.DisplayWall);
        }
        Assert.Single(transport.ScheduleReceipts, receipt => receipt.Projection == endpoint.Projection && receipt.Kind == ScheduleControlKind.Presented);
    }

    [Fact]
    public async Task RepeatedRunningEndpointCommitsItsNewClockEpochAndWaitsForNewHistory()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var before = SampleHistory(transport).Evidence;
        Assert.NotNull(before.Latest!.Value.Mapped);
        var exact = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.True(exact.Applicable);
        var sameEpoch = SampleHistory(transport).Evidence;
        Assert.Equal(before.ClockEpoch, sameEpoch.ClockEpoch);
        Assert.Equal(before.Latest, sameEpoch.Latest);

        transport.Recalibrate();
        var repeated = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.True(repeated.Applicable);
        Assert.Equal(exact.Response.Read.Capture, repeated.Response.Read.Capture);
        var recalibrated = SampleHistory(transport);
        Assert.True(recalibrated.Evidence.ClockEpoch > sameEpoch.ClockEpoch);
        Assert.Equal(sameEpoch.Latest!.Value.Capture, recalibrated.Evidence.Latest!.Value.Capture);
        Assert.NotEqual(sameEpoch.Latest.Value.Mapped, recalibrated.Evidence.Latest.Value.Mapped);
        Assert.Null(recalibrated.Evidence.After);
        Assert.Null(recalibrated.DisplayWall);
        await transport.Advance(1);
        var next = SampleHistory(transport).Evidence;
        Assert.Equal(recalibrated.Evidence.ClockEpoch, next.ClockEpoch);
        Assert.True(next.Latest!.Value.Tick.Value > recalibrated.Evidence.Latest.Value.Tick.Value);
    }

    private static WorkshopPresentationSample AssertPresentedOnce(WorkshopActivationAnimationTests.NativeClient transport, WorkshopResponse endpoint)
    {
        var client = transport.Client;
        Assert.DoesNotContain(transport.ScheduleReceipts, receipt => receipt.Projection == endpoint.Projection && receipt.Kind == ScheduleControlKind.Presented);
        transport.Frame();
        Assert.True(client.TryPresent(transport.FrameNumber, out var sample));
        Assert.Equal(endpoint.Read.Capture, sample.FeedbackCapture);
        Assert.Equal(endpoint.Read.Tick.Value * transport.Schedule.Settings.PhysicalStepsPerCommit, sample.SimulationTime.Time.Ordinal);
        Assert.Equal(PresentationQuality.Terminal, sample.Quality);
        client.RecordPresentation(sample, true, default);
        var receipt = Assert.Single(transport.ScheduleReceipts,
            control => control.Projection == endpoint.Projection && control.Kind == ScheduleControlKind.Presented);
        Assert.Equal(endpoint.Read.Epoch, client.Epoch);
        transport.Frame();
        Assert.False(client.TryPresent(transport.FrameNumber, out _), "The stopped endpoint presents once.");
        Assert.Equal(endpoint.Projection, receipt.Projection);
        return sample;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutonomousCompletionRequiresAnAdmittedTerminalRunRead(bool claimsLimit)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(1);
        var current = Committed(client);
        var count = transport.ScheduleReceipts.Count;
        var read = claimsLimit ? await transport.AdvanceWithoutDelivery(checked((int)settings.RunTickLimit - 1)) : current.Read;
        var publication = transport.LatestWorkerRead;
        if (claimsLimit)
        {
            var reported = await client.Execute(WorkshopCommandKind.ObserveMemory);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), reported.Response.Result);
            Assert.Equal(read.Tick, reported.Response.Read.Tick);
            Assert.Equal(read.Tick, Committed(client).Read.Tick);
        }
        var early = current with { Sequence = default, Kind = WorkshopResponseKind.AutonomousEndpoint, Publication = default,
            Phase = WorkshopSimulationPhase.Completed, Projection = new(current.Projection.Value + 1), Scene = transport.InstalledScene,
            Read = read, SourcePulse = new(read.Tick.Value) };
        Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(early, ScheduleTransition.Completed));
        Assert.Equal(count, transport.ScheduleReceipts.Count);
        Assert.Equal(current.Projection, Committed(client).Projection);
        Assert.Equal(read.Tick, Committed(client).Read.Tick);
        Assert.Equal(WorkshopSimulationPhase.Running, Committed(client).Phase);
        if (claimsLimit)
        {
            Assert.Equal(WorkshopResponseKind.Read, publication.Kind);
            transport.DeliverRead(publication);
            await transport.CompleteRun().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(WorkshopSimulationPhase.Completed, Committed(client).Phase);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutonomousCompletionOwnsResetGuardAfterLocalPresentation(bool relabel)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(checked((int)settings.RunTickLimit));
        var terminal = Committed(client);
        var prior = ReceiptAfter(client);
        var physicalReads = transport.DeliveredPhysicalReads;
        transport.HoldAnimationApplied = true;
        transport.ManualPresentation = true;
        var completion = transport.CompleteRun();
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        var endpoint = Committed(client);
        try
        {
            Assert.Equal(WorkshopResponseKind.AutonomousEndpoint, endpoint.Kind);
            Assert.Equal(WorkshopSimulationPhase.Completed, endpoint.Phase);
            transport.Recalibrate();
            AssertPresentedOnce(transport, endpoint);
            Assert.False(completion.IsCompleted);
            Assert.Equal(physicalReads, transport.DeliveredPhysicalReads);
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), actual.Result);
                Assert.Equal(WorkshopSimulationPhase.Completed, actual.Phase);
                Assert.Equal(endpoint.Projection, actual.Projection);
                Assert.Equal(endpoint.Read.Capture, actual.Read.Capture);
                Assert.Equal(endpoint.Read.PhysicalRevision, actual.Read.PhysicalRevision);
                Assert.Equal(endpoint.Read.Revision, actual.Read.Revision);
                return Encode(relabel ? actual with { Phase = WorkshopSimulationPhase.Faulted,
                    Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead) } : actual);
            };
            var reset = client.Execute(WorkshopCommandKind.Reset);
            if (relabel)
            {
                var error = await Assert.ThrowsAsync<ArgumentException>(() => reset.WaitAsync(timeout, cancellation));
                Assert.Equal("Faulted acknowledgement cannot be produced by this command.", error.Message);
                Assert.Equal(prior, ReceiptAfter(client));
                Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
            }
            else
            {
                var busy = await reset.WaitAsync(timeout, cancellation);
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busy.Response.Result);
                Assert.Equal(busy.Response.Sequence, ReceiptAfter(client).Sequence);
                Assert.Contains(busy.Response.Sequence, transport.CompletedAcknowledgements);
            }
            Assert.False(completion.IsCompleted);
            Assert.Equal(endpoint.Projection, Committed(client).Projection);
            Assert.Equal(endpoint.Read.Revision, Committed(client).Read.Revision);
            Assert.Equal(WorkshopSimulationPhase.Completed, Committed(client).Phase);
            Assert.Equal(physicalReads, transport.DeliveredPhysicalReads);
        }
        finally
        {
            transport.HoldAnimationApplied = false;
            transport.ManualPresentation = false;
            transport.ReleaseAnimationApplied();
        }

        await completion.WaitAsync(timeout, cancellation);
        var published = Committed(client);
        Assert.Equal(WorkshopResponseKind.Read, published.Kind);
        Assert.Equal(WorkshopSimulationPhase.Completed, published.Phase);
        Assert.Equal(endpoint.Projection, published.Projection);
        Assert.Equal(endpoint.Read.Capture, published.Read.Capture);
        Assert.Equal(terminal.Publication.Value + 1, published.Publication.Value);
        Assert.Equal(physicalReads + 1, transport.DeliveredPhysicalReads);
        Assert.Equal(published.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        Assert.True((await client.Execute(WorkshopCommandKind.Reset).WaitAsync(timeout, cancellation)).Applicable);
    }

    [Fact]
    public async Task AutonomousCompletionRequiresExactTerminalContentAndAcceptsActualCancelAuthority()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        var battery = PlacedParts.Battery(new(18), 3, 7, 0);
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(battery)));
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings)).Applicable);
        await client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(checked((int)settings.RunTickLimit));
        var terminal = Committed(client);
        Assert.Equal(new SimulationTick(settings.RunTickLimit), terminal.Read.Tick);

        var hold = new TaskCompletionSource();
        transport.BeforeWorkerPrepared = _ => new(hold.Task);
        transport.HoldNextAcknowledgement = true;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        transport.HoldNextAcknowledgement = true;
        var cancel = client.CancelPending();
        hold.SetResult();
        transport.BeforeWorkerPrepared = null;
        var afterCancel = transport.Committed;
        Assert.Equal(terminal.Read.PhysicalRevision, afterCancel.PhysicalRevision);
        Assert.True(afterCancel.Revision.Value > terminal.Read.Revision.Value);
        Assert.Equal(terminal.Read.Revision, Committed(client).Read.Revision);

        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            Assert.Equal(ScheduleTransition.Completed, transition);
            Assert.Equal(afterCancel.Revision, endpoint.Read.Revision);
            Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(endpoint with { Sequence = new(1) }));
            Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(endpoint with { Publication = new(1) }));
            Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(endpoint with { Scene = null }));
            Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(endpoint with { Phase = WorkshopSimulationPhase.Paused }));
            var source = endpoint.Read.Electrical[0];
            Assert.Equal(battery.Id, source.Owner);
            Assert.Equal(ElectricalEnable.Enabled, source.Enabled);
            var altered = source with { Enabled = ElectricalEnable.Disabled };
            var alternatives = new[]
            {
                endpoint with { Read = endpoint.Read with { Revision = new(terminal.Read.Revision.Value - 1) } },
                endpoint with { Read = endpoint.Read with { Revision = new(endpoint.Read.Revision.Value + 1) } },
                endpoint with { Read = endpoint.Read with { PhysicalRevision = new(endpoint.Read.PhysicalRevision.Value + 1) } },
                endpoint with { Read = endpoint.Read with { Electrical = new([altered]) } },
                endpoint with { Kind = WorkshopResponseKind.Acknowledgement, Sequence = new(1) }
            };
            var count = transport.ScheduleReceipts.Count;
            foreach (var candidate in alternatives)
            {
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(candidate, transition));
                Assert.Equal(count, transport.ScheduleReceipts.Count);
            }
        };

        var output = new List<WorkshopPhysicalPublication>();
        transport.PhysicalPublication = packet =>
        {
            output.Add(packet);
            var earlier = transport.DeliveredPhysicalReads;
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(packet.Response with
                { Publication = new(packet.Response.Publication.Value + 1) }));
            var changed = packet.Response with { Read = packet.Response.Read with { Revision = new(afterCancel.Revision.Value + 1) } };
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(changed));
            Assert.Equal(earlier, transport.DeliveredPhysicalReads);
        };
        transport.ManualPresentation = true;
        transport.HoldAnimationApplied = true;
        var completion = transport.CompleteRun();
        Assert.False(completion.IsCompleted);
        Assert.Empty(output);
        transport.ReleaseAnimationApplied();
        Assert.False(completion.IsCompleted);
        Assert.Empty(output);
        var completed = Committed(client);
        Assert.Equal(WorkshopSimulationPhase.Completed, completed.Phase);
        Assert.Equal("Physical completion must match its unconsumed autonomous Commit.", Assert.Throws<ArgumentException>(
            () => transport.DeliverRead(AsRead(completed) with { Publication = new(terminal.Publication.Value + 1) })).Message);
        Assert.Equal(WorkshopResponseKind.AutonomousEndpoint, Committed(client).Kind);
        Assert.Equal(default, completed.Sequence);
        Assert.Equal(default, completed.Publication);
        Assert.Equal(terminal.Read.Capture, completed.Read.Capture);
        Assert.Equal(terminal.Read.Electrical[0], completed.Read.Electrical[0]);
        Assert.Equal(afterCancel.Revision, completed.Read.Revision);
        transport.ReleaseAcknowledgement();
        transport.ReleaseAcknowledgement();
        var retiredCancel = await cancel;
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), retiredCancel.Response.Result);
        Assert.False(retiredCancel.Applicable);
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await reset).Response.Result.Outcome);
        Assert.Equal(completed.Projection, Committed(client).Projection);
        transport.Recalibrate();
        AssertPresentedOnce(transport, completed);
        var presented = transport.ScheduleReceipts.Count(receipt => receipt.Projection == completed.Projection &&
            receipt.Kind == ScheduleControlKind.Presented);
        await completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var publication = Assert.Single(output);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(publication.Read);
        Assert.Equal(client.Observation.Session, decoded.Session);
        Assert.Equal(terminal.Publication.Value + 1, decoded.Publication.Value);
        Assert.Equal(completed.Read.Revision, decoded.Read.Revision);
        Assert.Equal(completed.Read.PhysicalRevision, decoded.Read.PhysicalRevision);
        var poseTimestamp = WorkshopPoseRing.TimestampOffset(0, decoded.Read.Bodies.Count);
        Assert.Equal(decoded.Read.Capture!.Value.Time.Value, BinaryPrimitives.ReadInt64LittleEndian(publication.Pose.AsSpan(poseTimestamp)));
        Assert.Equal(completed.Read.Electrical[0], decoded.Read.Electrical[0]);
        Assert.Equal(WorkshopResponseKind.Read, decoded.Kind);
        Assert.Equal(decoded.Publication, Committed(client).Publication);
        var receipt = Assert.IsType<byte[]>(transport.LastPhysicalReceipt);
        Assert.Equal(24, receipt.Length);
        Assert.Equal(decoded.Session.Low, BinaryPrimitives.ReadUInt64LittleEndian(receipt));
        Assert.Equal(decoded.Session.High, BinaryPrimitives.ReadUInt64LittleEndian(receipt.AsSpan(8)));
        Assert.Equal(decoded.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(receipt.AsSpan(16)));
        Assert.Equal(completed.Read.Capture, Committed(client).Read.Capture);
        transport.Frame();
        Assert.False(client.TryPresent(transport.FrameNumber, out _));
        Assert.Equal(presented, transport.ScheduleReceipts.Count(receipt => receipt.Projection == completed.Projection &&
            receipt.Kind == ScheduleControlKind.Presented));
    }

    [Fact]
    public async Task SameSceneIdentityCannotAdmitDifferentCanonicalDeclarations()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var authored = Scene(new(2), new(18));
        var moved = Scene(new(2), new(18));
        var original = (WorkshopGenericInstance)moved.Instances[0];
        moved = moved with { Instances = new(original with { Cell = original.Cell with { X = original.Cell.X + 1 } }) };
        WorkshopResponse endpoint = default;
        var hold = new TaskCompletionSource();
        transport.BeforeWorkerPrepared = prepared =>
        {
            endpoint = prepared;
            return new(hold.Task);
        };
        var construct = transport.Construct(authored);
        try
        {
            var scene = Assert.IsAssignableFrom<ICompiledScene>(endpoint.Scene);
            var conflicting = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                moved, scene.Physics.Document, scene.Identity);
            Assert.Equal(scene.Identity, conflicting.Identity);
            var declared = scene.Physics.Bodies.ToArray().Single(body => body.Id == original.Id);
            var changed = conflicting.Physics.Bodies.ToArray().Single(body => body.Id == declared.Id);
            Assert.Equal(declared.Owner, changed.Owner);
            Assert.NotEqual(declared.Cell, changed.Cell);
            var count = transport.ScheduleReceipts.Count;
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(endpoint with { Scene = conflicting }, ScheduleTransition.Configure));
            Assert.Equal(count, transport.ScheduleReceipts.Count);
        }
        finally { hold.SetResult(); }
        var valid = await construct;
        Assert.True(valid.Applicable);
        Assert.Equal(original.Cell, Committed(client).Read.Bodies[0].Body.Cell);
        Assert.Equal(valid.Response.Projection, transport.Schedule.World.Epoch);
    }


    [Fact]
    public async Task ActuatorReadsRequireDeclaredSlotsAndMotorPresence()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var hinge = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(22), 5f, 5f, 0f, 0, 0, 0, 1);
        var pusher = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("linear_pusher"), new(23), -5f, 5f, 0f, 0, 0, 0, 1);
        var passive = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("spring"), new(24), 0f, 4f, 0f, 0, 0, 0, 1);
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(hinge, pusher, passive)));
        var motor = SupplyConsumer.Prismatic(Assert.Single(transport.InstalledScene.Physics.PrismaticDrives.ToArray()).Joint);
        var declaredHinge = SupplyConsumer.Revolute(Assert.Single(transport.InstalledScene.Physics.Revolutes.ToArray()).Id);
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            var actual = endpoint.Read.Presentation;
            Assert.Equal(0f, Assert.Single(actual.Actuators.ToArray(), row => row.Drive == declaredHinge).Coordinate);
            var count = transport.BrowserReceiptAttempts;
            var missingMotor = AlterActuator(actual, motor, row => row with { Motor = null });
            var retainedTravel = AlterActuator(actual, declaredHinge, row => row with { Coordinate = .25f });
            var initial = Assert.Single(actual.Actuators.ToArray(), row => row.Drive == motor).Motor!.Value;
            Assert.Equal(PrismaticDrivePhase.Unpowered, initial.Phase);
            Assert.Equal(0f, initial.Work);
            Assert.Equal(0f, initial.TickWork);
            foreach (var retained in new[] { initial with { Phase = PrismaticDrivePhase.Positive },
                initial with { Work = 1f }, initial with { TickWork = 1f } })
            {
                var changed = AlterActuator(actual, motor, row => row with { Motor = retained });
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(
                    endpoint with { Read = endpoint.Read with { Presentation = changed } }, transition));
                Assert.Equal(count, transport.BrowserReceiptAttempts);
            }
            var scene = endpoint.Scene!;
            Assert.Throws<ArgumentException>(() => RuntimeTestServices.Core.Presentation.ValidateAuthoredRead(
                endpoint.Read with { Presentation = missingMotor }, scene, endpoint.Read.Epoch));
            Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(
                endpoint with { Read = endpoint.Read with { Presentation = retainedTravel } }, transition));
            Assert.Equal(count, transport.BrowserReceiptAttempts);
        };
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.True(Assert.Single(reset.Response.Read.Presentation.Actuators.ToArray(), row => row.Drive == motor).Motor.HasValue);

        await client.Execute(WorkshopCommandKind.Run);
        var running = Committed(client);
        await transport.AdvanceWithoutDelivery();
        var next = transport.LatestWorkerRead;
        Assert.Null(next.Scene);
        var physical = next.Read.Presentation;
        var declaredMotor = Assert.Single(physical.Actuators.ToArray(), row => row.Drive == motor).Motor!.Value;
        var passiveDrive = Assert.Single(physical.Actuators.ToArray(), row => row.Drive.Kind == SupplyConsumerKind.PrismaticDrive &&
            row.Drive != motor);
        Assert.Null(passiveDrive.Motor);
        var missingSlot = OmitAdmissionActuator(physical, hinge.Id);
        var removedMotor = AlterActuator(physical, motor, row => row with { Motor = null });
        var undeclaredMotor = AlterActuator(physical, passiveDrive.Drive, row => row with { Motor = declaredMotor });
        var lowerStop = AlterActuator(physical, motor, row => row with { Lower = row.Lower - 1f });
        var upperStop = AlterActuator(physical, motor, row => row with { Upper = row.Upper + 1f });
        var hingeLower = AlterActuator(physical, declaredHinge, row => row with { Lower = row.Lower - 1f });
        var hingeUpper = AlterActuator(physical, declaredHinge, row => row with { Upper = row.Upper + 1f });
        foreach (var changed in new[] { missingSlot, removedMotor, undeclaredMotor, lowerStop, upperStop, hingeLower, hingeUpper })
        {
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(next with { Read = next.Read with { Presentation = changed } }));
            Assert.Equal(running.Read.Tick, Committed(client).Read.Tick);
            Assert.Equal(running.Read.Revision, client.Revision);
        }
        transport.DeliverRead(next);
        Assert.Equal(next.Publication, Committed(client).Publication);
        Assert.Equal(next.Read.Tick, Committed(client).Read.Tick);
        var installed = Committed(client).Read.Presentation.Actuators.ToArray();
        var slider = transport.InstalledScene.Physics.Prismatics.ToArray().Single(joint => joint.Id == motor.PrismaticJoint);
        var hingeStops = transport.InstalledScene.Physics.Revolutes[0];
        var sliderRead = Assert.Single(installed, row => row.Drive == motor);
        var hingeRead = Assert.Single(installed, row => row.Drive == declaredHinge);
        Assert.Equal((slider.Lower, slider.Upper), (sliderRead.Lower, sliderRead.Upper));
        Assert.Equal((hingeStops.Lower, hingeStops.Upper), (hingeRead.Lower, hingeRead.Upper));
    }

    private static PhysicsPresentationRead AlterActuator(PhysicsPresentationRead present, SupplyConsumer slot, Func<ActuatorDriveRead, ActuatorDriveRead> alter)
    {
        Assert.Single(present.Actuators.ToArray(), row => row.Drive == slot);
        var rows = present.Actuators.ToArray().Select(row => row.Drive == slot ? alter(row) : row).ToArray();
        return new(rows, present.Loads, present.Logic, present.Ropes, present.Guides, present.Surfaces,
            present.Transmissions, present.Retentions);
    }

    [Fact]
    public async Task ResetPrepareRequiresTheCanonicalAdmissionRead()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var scene = Scene(new(2), new(18));
        var battery = PlacedParts.Battery(new(12), 3, 4, 0);
        var plate = PlacedParts.Plate(new(13), 4, 1, 0, 1f, locked: true);
        var fan = FanIntegrationTests.Fan() with { Id = new(14) };
        var pulley = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(15), -2f, 6f, 0f, 0, 0, 0, 1);
        var other = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(16), 2f, 6f, 0f, 0, 0, 0, 1);
        var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(17), -5f, 6f, 0f, 0, 0, 0, 1);
        await transport.Construct(scene with { Instances = scene.Instances.With(battery).With(plate).With(fan).With(pulley).With(other).With(motor) });
        var built = Committed(client).Read;
        transport.BeforePrepareEndpoint = (endpoint, transition) =>
        {
            var body = endpoint.Read.Bodies[0];
            var source = endpoint.Read.Electrical[0];
            Assert.Equal(battery.Id, source.Owner);
            var moved = body with { Body = body.Body with { Cell = body.Body.Cell with { X = body.Body.Cell.X + 1 } } };
            var bodies = Enumerable.Range(0, endpoint.Read.Bodies.Count).Select(i => endpoint.Read.Bodies[i]).ToArray();
            bodies[0] = moved;
            var otherBalance = source.Balance with { Bulk = source.Balance.Bulk - 1f };
            var present = endpoint.Read.Presentation;
            var load = present.Loads[0];
            var airflow = endpoint.Read.Airflow[0];
            Assert.Equal(ContactLoadPhase.Empty, load.Phase);
            Assert.Equal(0f, load.MeasuredMass);
            Assert.Equal(AirflowAvailability.Unavailable, airflow.Availability);
            Assert.Equal(0f, airflow.FlowSpeed);
            Assert.Throws<ArgumentException>(() => new PhysicsAirflowRead([airflow with { FlowSpeed = 1f }]));
            var loaded = new PhysicsPresentationRead(present.Actuators, [load with { Phase = ContactLoadPhase.Loaded, MeasuredMass = 2f }],
                present.Logic, present.Ropes, present.Guides, present.Surfaces, present.Transmissions, present.Retentions);
            var mismatches = new[]
            {
                endpoint.Read with { PhysicalRevision = new(1) },
                endpoint.Read with { Bodies = new(bodies) },
                endpoint.Read with { Electrical = new([source with { Enabled = ElectricalEnable.Disabled }]) },
                endpoint.Read with { Electrical = new([source with { Balance = otherBalance }]) },
                endpoint.Read with { Presentation = loaded },
                endpoint.Read with { Airflow = new([airflow with { Availability = AirflowAvailability.Available }]) },
                endpoint.Read with { Airflow = new([airflow with { TransferPower = 1f }]) },
                endpoint.Read with { Airflow = new([airflow with { Work = new(1f) }]) },
                endpoint.Read with { Airflow = new([airflow with { JetLoss = new(1f) }]) },
                endpoint.Read with { Airflow = new([airflow with { CommitWork = new(1f) }]) },
                endpoint.Read with { Airflow = new([airflow with { CommitLoss = new(1f) }]) },
                endpoint.Read with { Presentation = MutateAdmissionPresentation(present, travel: true) },
                endpoint.Read with { Presentation = MutateAdmissionPresentation(present, travel: false) },
                endpoint.Read with { Presentation = PoweredAdmissionActuator(present, motor.Id) },
                endpoint.Read with { Presentation = OmitAdmissionActuator(present, motor.Id) },
                endpoint.Read with { Presentation = GuideOwnershipDefect(present, false) },
                endpoint.Read with { Presentation = GuideOwnershipDefect(present, true) },
                FutureCapture(endpoint.Read)
            };
            var count = transport.ScheduleReceipts.Count;
            foreach (var changed in mismatches)
            {
                Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(endpoint with { Read = changed }, transition));
                Assert.Equal(count, transport.ScheduleReceipts.Count);
            }
        };
        var reset = await client.Execute(WorkshopCommandKind.Reset);
        Assert.True(reset.Applicable);
        Assert.True(reset.Response.Read.PhysicalRevision.IsAdmission);
        Assert.Equal(built.Bodies[0].Body.Cell, reset.Response.Read.Bodies[0].Body.Cell);
        Assert.Equal(built.Electrical[0], reset.Response.Read.Electrical[0]);
        Assert.Equal(built.Presentation.Loads[0], reset.Response.Read.Presentation.Loads[0]);
        Assert.Equal(built.Airflow[0], reset.Response.Read.Airflow[0]);
        var resetPresentation = reset.Response.Read.Presentation;
        Assert.Equal(2, resetPresentation.Guides.Length);
        Assert.NotEqual(resetPresentation.Guides[0].Guide, resetPresentation.Guides[1].Guide);
        Assert.False(Assert.Single(resetPresentation.Actuators.ToArray(), drive => drive.Owner == motor.Id).SupplyClosed);
        await client.Execute(WorkshopCommandKind.Run);
        var running = Committed(client);
        await transport.AdvanceWithoutDelivery();
        var publication = transport.LatestWorkerRead;
        foreach (var foreign in new[] { false, true })
        {
            var changed = publication.Read with { Presentation = GuideOwnershipDefect(publication.Read.Presentation, foreign) };
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(publication with { Read = changed }));
            Assert.Equal(running.Read.Tick, Committed(client).Read.Tick);
        }
        transport.DeliverRead(publication);
        Assert.Equal(publication.Publication, Committed(client).Publication);
    }

    private static PhysicsPresentationRead GuideOwnershipDefect(PhysicsPresentationRead present, bool foreign)
    {
        var guides = present.Guides.ToArray();
        Assert.Equal(2, guides.Length);
        Assert.Equal(0f, guides[1].Travel);
        Assert.Equal(0f, guides[1].Angle);
        var changed = foreign ? new[] { guides[0], guides[1] with { Guide = new(ulong.MaxValue) } } : [guides[0]];
        return new(present.Actuators, present.Loads, present.Logic, present.Ropes, changed, present.Surfaces,
            present.Transmissions, present.Retentions);
    }

    private static PhysicsPresentationRead OmitAdmissionActuator(PhysicsPresentationRead present, GpuBodyId owner)
    {
        var retained = present.Actuators.ToArray().Where(drive => drive.Owner != owner).ToArray();
        Assert.Equal(present.Actuators.Length - 1, retained.Length);
        return new(retained, present.Loads, present.Logic, present.Ropes, present.Guides, present.Surfaces,
            present.Transmissions, present.Retentions);
    }

    private static PhysicsPresentationRead PoweredAdmissionActuator(PhysicsPresentationRead present, GpuBodyId owner)
    {
        var drives = present.Actuators.ToArray();
        var index = Array.FindIndex(drives, drive => drive.Owner == owner);
        Assert.True(index >= 0);
        Assert.False(drives[index].SupplyClosed);
        drives[index] = drives[index] with { SupplyClosed = true };
        return new(drives, present.Loads, present.Logic, present.Ropes, present.Guides, present.Surfaces,
            present.Transmissions, present.Retentions);
    }

    private static PhysicsPresentationRead MutateAdmissionPresentation(PhysicsPresentationRead present, bool travel)
    {
        var contextual = present.Guides.ToArray();
        Assert.Equal(2, contextual.Length);
        Assert.NotEqual(contextual[0].Guide, contextual[1].Guide);
        contextual[1] = travel ? contextual[1] with { Travel = .25f } : contextual[1] with { Angle = .5f };
        return new(present.Actuators, present.Loads, present.Logic, present.Ropes, contextual, present.Surfaces,
            present.Transmissions, present.Retentions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcknowledgementEmbeddedSceneMustMatchItsExactDeclarations(bool altered)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var authored = Scene(new(2), new(18));
        await transport.Construct(authored);
        var before = Committed(client);
        var receipt = ReceiptAfter(client);
        var scene = transport.InstalledScene;
        var candidate = scene;
        if (altered)
        {
            var body = (WorkshopGenericInstance)authored.Instances[0];
            var moved = body with { Cell = body.Cell with { X = body.Cell.X + 1 } };
            candidate = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                authored with { Instances = new(moved) }, scene.Physics.Document, scene.Identity);
            Assert.Equal(scene.Identity, candidate.Identity);
        }
        transport.TransformNextAcknowledgement = response => Encode(response with { Scene = candidate });
        var save = client.Execute(WorkshopCommandKind.ObserveMemory);
        if (altered)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => save);
            Assert.Equal(receipt, ReceiptAfter(client));
            Assert.Equal(before, Committed(client));
        }
        else
        {
            var valid = await save;
            Assert.True(valid.Applicable);
            Assert.Equal(scene.Identity, valid.Response.Scene!.Identity);
            Assert.Equal(valid.Response.Sequence, ReceiptAfter(client).Sequence);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SurfaceReadUsesInstalledSceneBeforePublication(bool missing)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await transport.Construct(SurfaceScene(new(1)));
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var before = Committed(client);
        Assert.True(client.TryRead(out _));
        await transport.AdvanceWithoutDelivery();
        var offered = transport.LatestWorkerRead;
        Assert.True(offered.Read.Tick.Value > before.Read.Tick.Value);
        Assert.Null(offered.Scene);

        Assert.Throws<ArgumentException>(() => transport.DeliverRead(
            WithSurfaceFrames(offered, missing ? null : new GpuBodyId(3))));
        AssertSurfaceEndpoint(before, Committed(client));
        Assert.Equal(before.Read.Revision, client.Revision);
        Assert.False(client.TryRead(out _));

        transport.DeliverRead(offered);
        AssertSurfaceEndpoint(offered, Committed(client));
        Assert.True(client.TryRead(out var history));
        AssertSurfaceEndpoint(offered, history);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MalformedSurfaceAcknowledgementIsRefusedAtOrderedArrival(bool missing)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await transport.Construct(SurfaceScene(new(1)));
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var before = Committed(client);
        var receipt = ReceiptAfter(client);
        Assert.True(client.TryRead(out _));
        await transport.AdvanceWithoutDelivery();

        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrived;
        WorkshopResponse genuine = default;
        transport.TransformNextAcknowledgement = response =>
        {
            genuine = response;
            return Encode(WithSurfaceFrames(response, missing ? null : new GpuBodyId(3)));
        };
        var pending = client.Execute(WorkshopCommandKind.ObserveMemory);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        try
        {
            Assert.False(pending.IsCompleted);
            Assert.True(genuine.Read.Tick.Value > before.Read.Tick.Value);
            Assert.Null(genuine.Scene);
            // Take receives the genuine bytes. A refusal can only come from the recorded ingress failure.
            transport.RewriteHeldAcknowledgement(_ => genuine);
        }
        finally { transport.ReleaseAcknowledgement(); }

        await Assert.ThrowsAsync<ArgumentException>(() => pending);
        Assert.Equal(receipt, ReceiptAfter(client));
        Assert.DoesNotContain(genuine.Sequence, transport.CompletedAcknowledgements);
        AssertSurfaceEndpoint(before, Committed(client));
        Assert.Equal(before.Read.Revision, client.Revision);
        Assert.False(client.TryRead(out _));

        var scene = transport.InstalledScene;
        transport.TransformNextAcknowledgement = response => Encode(response with { Scene = scene });
        var accepted = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.True(accepted.Applicable);
        Assert.Equal(scene.Identity, accepted.Response.Scene!.Identity);
        Assert.Equal(genuine.Read.Tick, accepted.Response.Read.Tick);
        Assert.Equal(new CompliantSurfaceRead(new(1), 0f), Assert.Single(accepted.Response.Read.Presentation.Surfaces.ToArray()));
        Assert.Equal(accepted.Response.Sequence, ReceiptAfter(client).Sequence);
        Assert.Contains(accepted.Response.Sequence, transport.CompletedAcknowledgements);
        Assert.DoesNotContain(genuine.Sequence, transport.CompletedAcknowledgements);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeldSurfaceAcknowledgementUsesItsCapturedScene(bool replaceFrame)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        GpuBodyId captured = new(1), replacement = new(2);
        await transport.Construct(SurfaceScene(captured));
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var earlier = Committed(client);
        await transport.AdvanceWithoutDelivery();

        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrived;
        WorkshopResponse genuine = default;
        transport.TransformNextAcknowledgement = response =>
        {
            genuine = response;
            return Encode(response);
        };
        var held = client.Execute(WorkshopCommandKind.ObserveMemory);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        WorkshopResponse installed;
        WorkshopCommandReceipt previous;
        try
        {
            Assert.False(held.IsCompleted);
            Assert.True(genuine.Read.Tick.Value > earlier.Read.Tick.Value);
            Assert.Equal(new CompliantSurfaceRead(captured, 0f), Assert.Single(genuine.Read.Presentation.Surfaces.ToArray()));
            Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
            Assert.True((await transport.Construct(SurfaceScene(replacement))).Applicable);
            installed = Committed(client);
            previous = ReceiptAfter(client);
            Assert.True(installed.Read.Epoch.Value > genuine.Read.Epoch.Value);
            Assert.Equal(new CompliantSurfaceRead(replacement, 0f), Assert.Single(installed.Read.Presentation.Surfaces.ToArray()));
            if (replaceFrame)
                transport.RewriteHeldAcknowledgement(response => WithSurfaceFrames(response, replacement));
        }
        finally { transport.ReleaseAcknowledgement(); }

        if (replaceFrame)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => held);
            Assert.Equal(previous, ReceiptAfter(client));
            Assert.DoesNotContain(genuine.Sequence, transport.CompletedAcknowledgements);
        }
        else
        {
            var admitted = await held;
            Assert.False(admitted.Applicable);
            AssertSurfaceEndpoint(genuine, admitted.Response);
            Assert.Equal(genuine.Sequence, ReceiptAfter(client).Sequence);
            Assert.Contains(genuine.Sequence, transport.CompletedAcknowledgements);
        }
        AssertSurfaceEndpoint(installed, Committed(client));
        Assert.Equal(installed.Read.Revision, client.Revision);
    }

    private static WorkshopConstruction SurfaceScene(GpuBodyId frame) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("trampoline"), frame, 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(3), 5, 3, 0, 0, 0, 0, 1)));

    private static WorkshopResponse WithSurfaceFrames(WorkshopResponse response, GpuBodyId? substitute)
    {
        var read = response.Read;
        var presentation = read.Presentation;
        var original = Assert.Single(presentation.Surfaces.ToArray());
        CompliantSurfaceRead[] surfaces = substitute is { } frame ? [original with { Frame = frame }] : [];
        return response with { Read = read with { Presentation = new(presentation.Actuators, presentation.Loads,
            presentation.Logic, presentation.Ropes, presentation.Guides, surfaces, presentation.Transmissions, presentation.Retentions) } };
    }

    private static void AssertSurfaceEndpoint(WorkshopResponse expected, WorkshopResponse actual)
    {
        Assert.Equal((expected.Sequence, expected.Kind, expected.Result, expected.Phase, expected.Session),
            (actual.Sequence, actual.Kind, actual.Result, actual.Phase, actual.Session));
        Assert.Equal((expected.Publication, expected.Cadence, expected.MasterGeneration, expected.Projection, expected.SourcePulse),
            (actual.Publication, actual.Cadence, actual.MasterGeneration, actual.Projection, actual.SourcePulse));
        Assert.Equal((expected.Read.Epoch, expected.Read.Tick, expected.Read.Revision, expected.Read.PhysicalRevision, expected.Read.Capture),
            (actual.Read.Epoch, actual.Read.Tick, actual.Read.Revision, actual.Read.PhysicalRevision, actual.Read.Capture));
        Assert.Equal(expected.Read.Presentation.Surfaces.ToArray(), actual.Read.Presentation.Surfaces.ToArray());
    }

    public enum HeldStore { Electrical, Drive }

    [Theory]
    [InlineData(HeldStore.Electrical, false)]
    [InlineData(HeldStore.Electrical, true)]
    [InlineData(HeldStore.Drive, false)]
    [InlineData(HeldStore.Drive, true)]
    public async Task HeldStoresRequireTheirDeclaredOwners(HeldStore store, bool foreign)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(13), 0, 4, 0, 0, 0, 0, 1,
            new([new(new("speed"), 6f), new(new("torque"), 20f)]));
        var battery = PlacedParts.Battery(new(12), 3, 4, 0);
        var scene = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(motor, battery),
            Connections: new(new WorkshopConnection(battery.Id, PortId.Supply, motor.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical)));
        await transport.Construct(scene);
        transport.HoldNextAcknowledgement = true;
        var held = client.Execute(WorkshopCommandKind.Save);
        var admitted = Committed(client);
        var source = admitted.Read.Electrical[0];
        var drive = admitted.Read.DriveTargets[0];
        Assert.Equal(battery.Id, source.Owner);
        Assert.Equal(motor.Id, drive.Owner);
        var newer = await client.Execute(WorkshopCommandKind.Reset);
        var previous = ReceiptAfter(client);
        if (foreign)
        {
            transport.RewriteHeldAcknowledgement(reply => reply with
            {
                Read = store == HeldStore.Electrical
                    ? reply.Read with { Electrical = new([reply.Read.Electrical[0] with { Owner = motor.Id }]) }
                    : reply.Read with { DriveTargets = new([reply.Read.DriveTargets[0] with { Owner = battery.Id }]) }
            });
        }
        transport.ReleaseAcknowledgement();
        if (foreign)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => held);
            Assert.Equal(previous, ReceiptAfter(client));
        }
        else
        {
            var valid = await held;
            Assert.False(valid.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), valid.Response.Result);
            Assert.Equal(source, valid.Response.Read.Electrical[0]);
            Assert.Equal(drive, valid.Response.Read.DriveTargets[0]);
        }
        Assert.Equal(newer.Response.Projection, Committed(client).Projection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeldContactWorkReadRequiresItsProducingDeclaration(bool foreign)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        WorkshopConstruction SceneWithWork(ulong revision, ulong owner) =>
            new(new(revision), WorkshopCadenceSettings.Default(),
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(5), 0, 6, 0, 0, 0, 0, 1),
                    PlacedParts.Bumper(new(owner), 0, 3, 0, 8f), PlacedParts.Battery(new(3), 3, 1, 0)),
                Connections: new(new WorkshopConnection(new(3), PortId.Supply, new(owner), PortId.PowerIn, WorkshopConnectionDomain.Electrical)));
        await transport.Construct(SceneWithWork(2, 6));
        transport.HoldNextAcknowledgement = true;
        var held = client.Execute(WorkshopCommandKind.Save);
        var genuine = Committed(client).Read.ContactWorks[0];
        Assert.Equal(new GpuBodyId(6), genuine.Owner);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
        var newer = await transport.Construct(SceneWithWork(3, 7));
        var replacement = newer.Response.Read.ContactWorks[0];
        Assert.Equal(new GpuBodyId(7), replacement.Owner);
        var previous = ReceiptAfter(client);
        if (foreign)
            transport.RewriteHeldAcknowledgement(reply => reply with { Read = reply.Read with { ContactWorks = new([replacement]) } });
        transport.ReleaseAcknowledgement();
        if (foreign)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => held);
            Assert.Equal(previous, ReceiptAfter(client));
        }
        else
        {
            var valid = await held;
            Assert.False(valid.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, valid.Response.Result.Outcome);
            Assert.Equal(genuine, valid.Response.Read.ContactWorks[0]);
        }
        Assert.Equal(newer.Response.Projection, Committed(client).Projection);
        Assert.Equal(replacement, Committed(client).Read.ContactWorks[0]);
    }

    private static WorkshopConstruction Scene(ConstructionRevision revision, GpuBodyId owner) =>
        new(revision, WorkshopCadenceSettings.Default(), new(WorkshopInput.Generic(
            RuntimeTestServices.Bundle, new PartId("ball"), owner, 3, 7, 0, 0, 0, 0, 1)));

    private static WorkshopResponse CarryForeignRead(WorkshopResponse response, WorkshopRead foreign)
    {
        // Preserve the foreign scene's complete body and motion pair under the pinned envelope's world and clock.
        var sample = foreign.Bodies[0];
        var rebased = sample with { Body = sample.Body with { Epoch = response.Read.Epoch.Value } };
        return response with { Read = foreign with { Epoch = response.Read.Epoch, Capture = response.Read.Capture, Bodies = new([rebased]) } };
    }

    private static WorkshopResponse AsRead(WorkshopResponse response) => response with
    {
        Kind = WorkshopResponseKind.Read, Sequence = default, Publication = new(1), Scene = null
    };

    private static WorkshopResponse Committed(BrowserWorkshopClient client) =>
        client.Observation.Query(client.Observation.Session, WorkshopObservationQuery.Committed).Value;

    private static WorkshopCommandReceipt ReceiptAfter(BrowserWorkshopClient client) =>
        client.Observation.Receipts(client.Observation.Session, default).Value![^1];

    private static byte[] Encode(WorkshopResponse response) => WorkshopWireFlatBuffers.EncodeResponse(response);

    [Fact]
    public void ForeignUnknownClosedAndRetiredAccessHasTypedRefusals()
    {
        var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        Assert.Equal(WorkshopObservationRefusal.ForeignSession, port.Query(new(3, 4), WorkshopObservationQuery.Committed).Refusal);
        Assert.Equal(WorkshopObservationRefusal.UnknownQuery, port.Query(port.Session, (WorkshopObservationQuery)99).Refusal);
        var cursors = Enumerable.Range(0, 40).Select(_ => port.OpenEvents(port.Session).Value).ToArray();
        Assert.Equal(40, cursors.Distinct().Count());
        foreach (var cursor in cursors)
        {
            Assert.Equal(WorkshopObservationRefusal.None, port.ReadEvents(cursor).Refusal);
            Assert.Equal(WorkshopObservationRefusal.None, port.CloseEvents(cursor));
            Assert.Equal(WorkshopObservationRefusal.ClosedCursor, port.ReadEvents(cursor).Refusal);
        }
        transport.Dispose();
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.OpenEvents(port.Session).Refusal);
        Assert.NotNull(port.Terminal);
        Assert.Contains("disposed", port.Terminal.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void WorkerDiagnosticsAreDecodedBeforePublicationAndGrowWithoutLosingFaultDetail()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        var after = port.Diagnostics(port.Session, default).Value![^1].Ordinal;
        var source = new WorkshopDiagnostics();
        for (var i = 0; i < 70; i++) source.Fault(FaultSite.Advance, new InvalidOperationException("fault " + i));
        var bytes = WorkshopWireFlatBuffers.EncodeObservations(new(port.Session, WorkshopRuntimeRole.Simulation, source.Snapshot().ToImmutableArray()));
        transport.DeliverObservation(bytes);
        bytes.AsSpan().Clear();
        var records = port.Diagnostics(port.Session, after).Value!;
        Assert.Equal(70, records.Length);
        for (var i = 0; i < records.Length; i++)
        {
            Assert.Equal(after.Value + (ulong)i + 1, records[i].Ordinal.Value);
            var fault = Assert.IsType<WorkshopFaultDiagnostic>(records[i].Record);
            Assert.Equal(WorkshopFaultKind.Fault, fault.Kind);
            Assert.Equal(FaultSite.Advance, fault.Site);
            Assert.Equal(typeof(InvalidOperationException).FullName, fault.ExceptionType);
            Assert.Contains("fault " + i, fault.Detail, StringComparison.Ordinal);
        }
        records[0] = default;
        Assert.IsType<WorkshopFaultDiagnostic>(port.Diagnostics(port.Session, after).Value![0].Record);
        Assert.Empty(port.Diagnostics(port.Session, records[^1].Ordinal).Value!);
        Assert.Equal(WorkshopObservationRefusal.InvalidCursor, port.Diagnostics(port.Session, new(ulong.MaxValue)).Refusal);
        Assert.Equal(WorkshopObservationRefusal.ForeignSession, port.Diagnostics(new(7, 9), default).Refusal);
    }

    [Fact]
    public async Task RealTraceCaptureCrossesTheTypedTransportAsDecodedBodiesAndTerminalStatus()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var construction = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f));
        await transport.Construct(construction);
        var port = transport.Client.Observation;
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var trace = new WorkshopTrace();
        var profile = new WorkshopGpuProfile(construction.Settings.Simulation, construction.Settings.Physical, before.Cadence);
        trace.Begin(port.Session, CompiledSceneFixture.Compile(construction), before.Read.Epoch, before.Projection, profile);
        trace.Append(WorkshopTraceRecord.Encode(new(before.Read.Epoch, before.Read.Tick, before.Read.Bodies, before.Read.Captures), profile));
        trace.FinishCapture(TraceEnd.Reset); trace.Flush(WorkshopSimulationPhase.Building);
        var bytes = WorkshopWireFlatBuffers.EncodeObservations(new(port.Session, WorkshopRuntimeRole.Simulation, trace.Diagnostics.Snapshot().ToImmutableArray()));
        transport.DeliverObservation(bytes);
        var records = port.Diagnostics(port.Session, default).Value!.Select(receipt => receipt.Record).OfType<WorkshopCaptureDiagnostic>().ToArray();
        var begin = Assert.Single(records, record => record.Kind == WorkshopCaptureKind.Pose && record.Stage == WorkshopCaptureStage.Begin);
        var original = port.Authored(port.Session, begin.Scene!.Value);
        Assert.Equal(WorkshopObservationRefusal.None, original.Refusal);
        Assert.Equal(construction, original.Value.Construction);
        Assert.Equal(port.Session, original.Value.Command.Session);
        Assert.Equal(TraceEnd.Reset, begin.End); Assert.Equal(TraceTimingStatus.Incomplete, begin.Status);
        var chunk = Assert.Single(records, record => record.Kind == WorkshopCaptureKind.Pose && record.Stage == WorkshopCaptureStage.Chunk);
        var sample = Assert.Single(chunk.Samples);
        Assert.Equal(before.Read.Epoch, sample.Epoch); Assert.Equal(before.Read.Tick, sample.Tick);
        Assert.Equal(before.Read.Bodies.Count, sample.Bodies.Count);
        for (var i = 0; i < sample.Bodies.Count; i++)
        {
            Assert.Equal(before.Read.Bodies[i].Body, sample.Bodies[i].Body);
            Assert.Equal(before.Read.Bodies[i].Rotation, sample.Bodies[i].Rotation);
        }
        Assert.Contains(records, record => record.Kind == WorkshopCaptureKind.Timing && record.Stage == WorkshopCaptureStage.End &&
            record.Status == TraceTimingStatus.Incomplete && record.Count == 0);
    }

    [Fact]
    public async Task ForeignOrMalformedDiagnosticTransportRetiresOnlyObservationAndKeepsGameplayCommitted()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var foreign = WorkshopWireFlatBuffers.EncodeObservations(new(new(9, 11), WorkshopRuntimeRole.Animation,
            [new AnimationDeferralDiagnostic(AnimationDeferralCause.Preparation, 1)]));
        transport.DeliverObservation(foreign);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
        Assert.Contains("Foreign observation", port.Terminal!.Value.Detail, StringComparison.Ordinal);
        var reply = await client.Execute(WorkshopCommandKind.Save);
        Assert.Equal(WorkshopCommandOutcome.Applied, reply.Response.Result.Outcome);
        Assert.Equal(before.Read.Epoch, reply.Response.Read.Epoch);
        Assert.Equal(before.Read.Tick, reply.Response.Read.Tick);
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeObservations(foreign.AsSpan(0, foreign.Length - 1)));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeObservations(new(port.Session, WorkshopRuntimeRole.Animation,
            [new AnimationDeferralDiagnostic((AnimationDeferralCause)99, 1)])));
    }

    [Fact]
    public async Task TransportRetirementImmediatelyRefusesObservationAndKeepsTheFullTerminalExplanation()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var cursor = port.OpenEvents(port.Session).Value;
        transport.RetireTransport("worker terminated: complete external reason");
        Assert.Equal(WorkshopObservationRefusal.Retired, port.ReadEvents(cursor).Refusal);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Receipts(port.Session, default).Refusal);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Diagnostics(port.Session, default).Refusal);
        Assert.Equal("worker terminated: complete external reason", port.Terminal!.Value.Detail);
        var sent = transport.SentCommands;
        await transport.Client.DisposeAsync();
        Assert.Equal(sent, transport.SentCommands);
        Assert.Equal(1, transport.Disposals);
        Assert.Single(Assert.IsType<WorkshopDiagnostics>(transport.Client.Diagnostics).Snapshot().OfType<WorkshopFaultDiagnostic>(),
            fault => fault.Site == FaultSite.Transport);
    }

    [Fact]
    public async Task ExplicitDisposalSettlesOnlyItsOwnAckWhenItOvertakesAnArrivedSave()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        transport.HoldNextDispatch = true;
        transport.HoldNextAcknowledgement = true;
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.NextAcknowledgementArrival = arrived;
        var held = client.Execute(WorkshopCommandKind.Save);
        var identity = client.Pending!.Value;
        transport.ReleaseDispatch();
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(held.IsCompleted);
        WorkshopResponse? disposed = null;
        transport.OnTerminal = response => disposed = response;
        await client.DisposeAsync();
        var exactDispose = Assert.IsType<WorkshopResponse>(disposed);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), exactDispose.Result);
        Assert.Equal(WorkshopSimulationPhase.Disposed, exactDispose.Phase);
        Assert.Contains(exactDispose.Sequence, transport.CompletedAcknowledgements);
        transport.ReleaseAcknowledgement();
        var error = await Assert.ThrowsAsync<WorkshopTransportException>(() =>
            held.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(identity, error.Identity);
        Assert.Equal(WorkshopTransportState.Indeterminate, error.State);
        Assert.IsType<WorkshopDispatchRetiredException>(error.InnerException);
        Assert.DoesNotContain(identity.Sequence, transport.CompletedAcknowledgements);
        Assert.Equal(1, transport.Disposals);
    }

    [Fact]
    public async Task RetirementAfterArrivalPreservesTheExactUnresolvedLease()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.HoldNextAcknowledgement = true;
        transport.HoldNextDispatch = true;
        transport.NextAcknowledgementArrival = arrived;
        var pending = client.Execute(WorkshopCommandKind.Save);
        var identity = client.Pending!.Value;
        transport.ReleaseDispatch();
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(pending.IsCompleted);
        Assert.Equal(identity.Sequence, transport.ProducedAcknowledgements[^1]);
        var commands = transport.SentCommands;
        transport.RetireTransport("Exact terminal cause after worker ACK ingress.");
        Assert.Equal(WorkshopTransportState.Indeterminate, client.TransportState);
        await client.DisposeAsync();
        Assert.Equal(WorkshopTransportState.RecoveryBlocked, client.TransportState);
        transport.ReleaseAcknowledgement();
        var fault = await Assert.ThrowsAsync<WorkshopTransportException>(
            () => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(identity, fault.Identity);
        Assert.Equal(WorkshopTransportState.Indeterminate, fault.State);
        Assert.Equal("Exact terminal cause after worker ACK ingress.", fault.InnerException!.Message);
        Assert.Null(client.Pending);
        Assert.DoesNotContain(identity.Sequence, transport.CompletedAcknowledgements);
        Assert.Equal(1, transport.Disposals);
        Assert.Equal(commands, transport.SentCommands);
    }

    public enum PayloadDefect { Absent, Mismatched, Multiple, Unknown }
    [Theory]
    [InlineData(PayloadDefect.Absent)]
    [InlineData(PayloadDefect.Mismatched)]
    [InlineData(PayloadDefect.Multiple)]
    [InlineData(PayloadDefect.Unknown)]
    public void DiagnosticKindsRequireExactlyTheirMatchingConcretePayload(PayloadDefect defect)
    {
        var builder = new FlatBufferBuilder(256);
        var fault = W.FaultObservation.CreateFaultObservation(builder, (uint)WorkshopFaultKind.Fault, (uint)FaultSite.Advance,
            builder.CreateString("System.InvalidOperationException"), builder.CreateString("cause"));
        var deferred = W.DeferralObservation.CreateDeferralObservation(builder, (uint)AnimationDeferralCause.Preparation, 1);
        var record = W.DiagnosticObservation.CreateDiagnosticObservation(builder,
            defect == PayloadDefect.Unknown ? (W.ObservationPayload)255 : W.ObservationPayload.Fault,
            faultOffset: defect is PayloadDefect.Multiple or PayloadDefect.Unknown ? fault : default,
            deferralOffset: defect is PayloadDefect.Multiple or PayloadDefect.Mismatched ? deferred : default);
        var records = W.WorkshopObservationBatch.CreateRecordsVector(builder, [record]);
        var identity = new byte[16]; new RuntimeSessionId(101, 206).WriteTo(identity);
        var session = W.WorkshopObservationBatch.CreateSessionVector(builder, identity);
        var batch = W.WorkshopObservationBatch.CreateWorkshopObservationBatch(builder, session, (uint)WorkshopRuntimeRole.Simulation, records);
        builder.FinishSizePrefixed(batch.Value, WorkshopWireFlatBuffers.FileIdentifier(W.WireRootIdentifier.WorkshopObservationBatch));
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeObservations(builder.SizedByteArray()));
    }

    [Fact]
    public async Task TransferDiagnosticsKeepEveryPaidTickAfterLaterCommittedReads()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(5), 0, 6, 0, 0, 0, 0, 1),
                PlacedParts.Bumper(new(6), 0, 3, 0, 8f), PlacedParts.Battery(new(3), 3, 1, 0)),
            Connections: new(new WorkshopConnection(new(3), PortId.Supply, new(6), PortId.PowerIn, WorkshopConnectionDomain.Electrical)));
        await transport.Construct(construction);
        var client = transport.Client; var port = client.Observation;
        Assert.False(port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read.CarriesBalanceTransfer());
        await client.Execute(WorkshopCommandKind.Run);
        var expected = new List<(SimulationTick Tick, float Remaining, float Debit, float Supplied)>();
        for (var tick = 0; tick < 360; tick++)
        {
            await transport.Advance(1);
            var response = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
            if (!response.Read.CarriesBalanceTransfer()) continue;
            var source = response.Read.Electrical[0];
            expected.Add((response.Read.Tick, source.Remaining.Value, source.Debit.Value, response.Read.EnergyStores[0].Supplied.Value));
        }
        Assert.NotEmpty(expected);
        await transport.Advance(2);
        var actual = port.Diagnostics(port.Session, default).Value!.Select(receipt => receipt.Record)
            .OfType<WorkshopTransferDiagnostic>().ToArray();
        Assert.Equal(expected.Count, actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            var read = actual[i].Response.Read;
            Assert.Equal(expected[i], (read.Tick, read.Electrical[0].Remaining.Value, read.Electrical[0].Debit.Value, read.EnergyStores[0].Supplied.Value));
        }
        Assert.True(port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read.Tick.Value > actual[^1].Response.Read.Tick.Value);
    }

    [Fact]
    public void EarlyDiscoveryHasNoTransportCursorUntilClientCreationCompletes()
    {
        var journal = new WorkshopDiagnostics();
        var port = new WorkshopObservation(RuntimeTestServices.Core, new(101, 206), journal);
        using var transport = new WorkshopActivationAnimationTests.NativeClient(port, journal, beforeReady: () =>
            Assert.Equal(WorkshopObservationRefusal.NotCommitted, port.OpenEvents(port.Session).Refusal));
        Assert.Same(port, transport.Client.Observation);
        var opened = port.OpenEvents(port.Session);
        Assert.Equal(WorkshopObservationRefusal.None, opened.Refusal);
        Assert.Equal(WorkshopObservationRefusal.None, port.CloseEvents(opened.Value));
    }

    [Theory]
    [InlineData(StartupFailure.Bootstrap)]
    [InlineData(StartupFailure.Qualification)]
    [InlineData(StartupFailure.Initialize)]
    public void StartupFailureRetiresTheOriginalSessionWithReadableDetail(StartupFailure failure)
    {
        var diagnostics = new WorkshopDiagnostics();
        var port = new WorkshopObservation(RuntimeTestServices.Core, new(101, 206), diagnostics);
        Assert.Equal(WorkshopObservationRefusal.NotCommitted, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
        var error = Record.Exception(() => new WorkshopActivationAnimationTests.NativeClient(port, diagnostics, failure));
        Assert.NotNull(error);
        Assert.Contains(error.Message, port.Terminal!.Value.Detail, StringComparison.Ordinal);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
        Assert.Contains(diagnostics.Snapshot(), record => record is WorkshopFaultDiagnostic { Site: FaultSite.Startup });
    }

    [Fact]
    public async Task ARecoveredTransferPublicationReportsTheLostRecordAndKeepsTheSimulationRunning()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(5), 0, 6, 0, 0, 0, 0, 1),
                PlacedParts.Bumper(new(6), 0, 3, 0, 8f), PlacedParts.Battery(new(3), 3, 1, 0)),
            Connections: new(new WorkshopConnection(new(3), PortId.Supply, new(6), PortId.PowerIn, WorkshopConnectionDomain.Electrical)));
        await transport.Construct(construction);
        var port = transport.Client.Observation;
        var first = true;
        transport.DiagnosticDelivery = bytes =>
        {
            if (first) { first = false; throw new System.IO.IOException("transfer output interrupted"); }
            transport.DeliverObservation(bytes);
        };
        await transport.Client.Execute(WorkshopCommandKind.Run);
        await transport.Advance(360);
        Assert.Contains("BalanceTransfer", port.Terminal!.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("transfer output interrupted", port.Terminal.Value.Detail, StringComparison.Ordinal);
        var terminal = port.Terminal;
        await transport.Advance(2);
        Assert.Equal(terminal, port.Terminal);
        var paused = await transport.Client.Execute(WorkshopCommandKind.Pause);
        Assert.Equal(WorkshopCommandOutcome.Applied, paused.Response.Result.Outcome);
        Assert.Equal(WorkshopSimulationPhase.Paused, paused.Response.Phase);
        Assert.True(paused.Response.Read.Tick.Value > 0);
    }

    [Fact]
    public async Task ARecoveredWorkerPublicationKeepsDroppedCaptureDetailVisibleWithoutFaultingGameplay()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var construction = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f));
        await transport.Construct(construction);
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var fail = true;
        WorkshopDiagnostics producer = null!;
        producer = new(record => producer.Publish(record, port.Session, WorkshopRuntimeRole.Simulation, bytes =>
        {
            if (fail) { fail = false; throw new System.IO.IOException("capture destination interrupted"); }
            transport.DeliverObservation(bytes);
        }));
        var trace = new WorkshopTrace(producer);
        var profile = new WorkshopGpuProfile(construction.Settings.Simulation, construction.Settings.Physical, before.Cadence);
        trace.Begin(port.Session, CompiledSceneFixture.Compile(construction), before.Read.Epoch, before.Projection, profile);
        trace.Append(WorkshopTraceRecord.Encode(new(before.Read.Epoch, before.Read.Tick, before.Read.Bodies, before.Read.Captures), profile)); trace.FinishCapture(TraceEnd.Reset);
        trace.Flush(WorkshopSimulationPhase.Building);
        Assert.Contains("Capture", port.Terminal!.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("System.IO.IOException: capture destination interrupted", port.Terminal.Value.Detail, StringComparison.Ordinal);
        var retained = port.Terminal;
        producer.Fault(FaultSite.TraceFlush, new InvalidOperationException("later recovered diagnostic"));
        Assert.Equal(retained, port.Terminal);
        var save = await transport.Client.Execute(WorkshopCommandKind.Save);
        Assert.Equal(WorkshopCommandOutcome.Applied, save.Response.Result.Outcome);
        Assert.Equal(before.Read.Epoch, save.Response.Read.Epoch);
    }

    [Theory]
    [InlineData(TraceEnd.Complete, 10, true)]
    [InlineData(TraceEnd.Reset, 10, false)]
    [InlineData(TraceEnd.Complete, 9, false)]
    public void CompleteCaptureTerminalMetadataMustAgreeAtBothCodecBoundaries(TraceEnd end, int count, bool admitted)
    {
        var profile = new WorkshopGpuProfile(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
        var diagnostic = new WorkshopCaptureDiagnostic(WorkshopCaptureKind.Timing, WorkshopCaptureStage.End, new(101, 206), 1, new(1), profile,
            end, TraceTimingStatus.Complete, 10, count, 0, 1, 0, null, [], []);
        var batch = new WorkshopObservationBatch(new(101, 206), WorkshopRuntimeRole.Simulation, [diagnostic]);
        if (admitted)
        {
            var decoded = Assert.IsType<WorkshopCaptureDiagnostic>(Assert.Single(WorkshopWireFlatBuffers.DecodeObservations(WorkshopWireFlatBuffers.EncodeObservations(batch)).Records));
            Assert.Equal(TraceTimingStatus.Complete, decoded.Status); Assert.Equal(end, decoded.End);
            Assert.Equal(count, decoded.Count); Assert.Equal(10, decoded.ExpectedCount);
        }
        else Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeObservations(batch));
        var builder = new FlatBufferBuilder(256);
        var captureSession = new byte[16]; batch.Session.WriteTo(captureSession);
        var capture = W.CaptureObservation.CreateCaptureObservation(builder, (uint)WorkshopCaptureKind.Timing, (uint)WorkshopCaptureStage.End,
            1, 1, (uint)profile.Cadence, (uint)profile.Physical, 1, (uint)end, (uint)TraceTimingStatus.Complete, 10, count,
            sessionOffset: W.CaptureObservation.CreateSessionVector(builder, captureSession),
            samplesOffset: W.CaptureObservation.CreateSamplesVector(builder, []),
            millisecondsOffset: W.CaptureObservation.CreateMillisecondsVector(builder, []));
        var record = W.DiagnosticObservation.CreateDiagnosticObservation(builder, W.ObservationPayload.Capture, captureOffset: capture);
        var records = W.WorkshopObservationBatch.CreateRecordsVector(builder, [record]);
        var identity = new byte[16]; batch.Session.WriteTo(identity);
        var root = W.WorkshopObservationBatch.CreateWorkshopObservationBatch(builder,
            W.WorkshopObservationBatch.CreateSessionVector(builder, identity), (uint)batch.Role, records);
        builder.FinishSizePrefixed(root.Value, WorkshopWireFlatBuffers.FileIdentifier(W.WireRootIdentifier.WorkshopObservationBatch));
        if (admitted) Assert.Equal(count, Assert.IsType<WorkshopCaptureDiagnostic>(Assert.Single(WorkshopWireFlatBuffers.DecodeObservations(builder.SizedByteArray()).Records)).Count);
        else Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeObservations(builder.SizedByteArray()));
    }

    [Fact]
    public void CompleteCaptureChunksUseLocalCountsWithoutPretendingTheyAreTerminalTotals()
    {
        var diagnostic = new WorkshopCaptureDiagnostic(WorkshopCaptureKind.Timing, WorkshopCaptureStage.Chunk, new(101, 206), 1, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)), TraceEnd.Complete, TraceTimingStatus.Complete,
            10, 1, 0, 10, 1, null, [], [0.5]);
        var value = Assert.IsType<WorkshopCaptureDiagnostic>(Assert.Single(WorkshopWireFlatBuffers.DecodeObservations(
            WorkshopWireFlatBuffers.EncodeObservations(new(new(101, 206), WorkshopRuntimeRole.Simulation, [diagnostic]))).Records));
        Assert.Equal(10, value.ExpectedCount); Assert.Equal(1, value.Count); Assert.Equal(0.5, Assert.Single(value.Milliseconds));
    }

    [Fact]
    public void ProductionConstructionProjectionIncludesPuzzleConfigurationAndConnectionDomains()
    {
        var construction = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(0.45f));
        var command = new WorkshopCommand(new(7), WorkshopCommandKind.Construct, new(2), new(3), CompiledSceneFixture.Compile(construction), Session: new(101, 206));
        using var dto = WorkshopObservationProjection.Construction<ExternalObject>(new(command.Scene!.Identity, command with { Scene = null }, construction));
        Assert.Equal("7", dto.Fields["sequence"]); Assert.Equal((int)WorkshopCommandKind.Construct, dto.Fields["kind"]);
        var puzzle = Assert.IsType<ExternalObject>(dto.Fields["puzzle"]);
        Assert.Equal("first_principles", puzzle.Fields["id"]); Assert.Equal(0.45f, puzzle.Fields["precision"]);
        var goal = Assert.IsType<ExternalObject>(puzzle.Fields["goal"]);
        Assert.Equal((int)construction.Puzzle.Goal.Kind, goal.Fields["kind"]);
        Assert.Equal(construction.Puzzle.Goal.Target.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), goal.Fields["target"]);
        var balanced = Assert.IsType<ExternalObject>(Assert.IsType<ExternalObject>(puzzle.Fields["primary"]).Fields["balanced"]);
        Assert.Equal(construction.Puzzle.PrimaryAssistance.Balanced.CaptureMargin.Value, balanced.Fields["captureMargin"]);
        Assert.Equal(11, balanced.Fields.Count);
        var connected = construction with { Connections = new(new WorkshopConnection(new(1), PortId.ActivationOut,
            new(2), PortId.ActivationIn, WorkshopConnectionDomain.Activation)) };
        using var wired = WorkshopObservationProjection.Construction<ExternalObject>(new(command.Scene!.Identity, command with { Scene = null }, connected));
        var connection = Assert.Single(Assert.IsType<ExternalObject>(wired.Fields["connections"]).Items);
        Assert.Equal((int)WorkshopConnectionDomain.Activation, connection.Fields["domain"]);
        Assert.Equal("ActivationOut", connection.Fields["output"]);
        Assert.Equal("ActivationIn", connection.Fields["input"]);
        Assert.Null(WorkshopObservationProjection.OccurrenceKind(default));
        Assert.Throws<ArgumentException>(() => WorkshopObservationProjection.OccurrenceKind(new((ActivationOccurrenceKind)99, new(1), default, default)));
        Assert.Equal(7, WorkshopObservationProjection.EnumValue(WorkshopRejection.InvalidRead));
        Assert.Throws<ArgumentException>(() => WorkshopObservationProjection.EnumValue((WorkshopRejection)6));
        Assert.Throws<ArgumentException>(() => WorkshopObservationProjection.EnumValue((WorkshopConnectionDomain)99));
    }


    [Fact]
    public async Task LocalJournalFailureReleasesEveryCursorAndPreservesGameplay()
    {
        var diagnostics = new WorkshopDiagnostics();
        using var transport = new WorkshopActivationAnimationTests.NativeClient(diagnostics: diagnostics);
        var port = transport.Client.Observation;
        var first = port.OpenEvents(port.Session).Value;
        port.OpenEvents(port.Session);
        Assert.Equal(2, transport.OpenObserverCount);
        diagnostics.Capture(() => throw new InvalidOperationException("local capture unavailable"));
        Assert.Equal(0, transport.OpenObserverCount);
        Assert.Contains("local capture unavailable", port.Terminal!.Value.Detail, StringComparison.Ordinal);
        Assert.Equal(WorkshopObservationRefusal.Retired, port.CloseEvents(first));
        Assert.Equal(WorkshopObservationRefusal.Retired, port.Query(port.Session, WorkshopObservationQuery.Committed).Refusal);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await transport.Client.Execute(WorkshopCommandKind.Save)).Response.Result.Outcome);
    }

    [Fact]
    public async Task TwoManagedCursorsObserveCausalImpactInEachAdmittedRun()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client; var port = client.Observation;
        await transport.Construct(new(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(5), 0, 6, 0, 0, 0, 0, 1),
                PlacedParts.Bumper(new(6), 0, 3, 0, 8f), PlacedParts.Battery(new(3), 3, 1, 0)),
            Connections: new(new WorkshopConnection(new(3), PortId.Supply, new(6), PortId.PowerIn, WorkshopConnectionDomain.Electrical))));
        var first = port.OpenEvents(port.Session).Value; var second = port.OpenEvents(port.Session).Value;
        SimulationEpoch previous = default;
        for (var run = 0; run < 2; run++)
        {
            await client.Execute(WorkshopCommandKind.Run);
            await transport.Advance(360); // Three game seconds allow the falling ball to reach the bumper.
            var committed = port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read;
            Assert.NotEqual(previous, committed.Epoch);
            foreach (var cursor in new[] { first, second })
            {
                var delivered = port.ReadEvents(cursor).Value!;
                Assert.Equal(committed.Epoch.Value, delivered.Epoch);
                Assert.Contains(delivered.Records, record => record.Kind == CuriousContraptions.Abstractions.SimulationEventKind.Impact &&
                    record.Source.Value == 6 && record.Other == 5 && record.Tick > 0 && record.Tick <= committed.Tick.Value);
                Assert.Empty(port.ReadEvents(cursor).Value!.Records);
            }
            previous = committed.Epoch;
            await client.Execute(WorkshopCommandKind.Reset);
            foreach (var cursor in new[] { first, second })
            {
                var reset = port.ReadEvents(cursor).Value!;
                Assert.Equal(port.Query(port.Session, WorkshopObservationQuery.Committed).Value.Read.Epoch.Value, reset.Epoch);
                Assert.DoesNotContain(reset.Records, record => record.Kind == CuriousContraptions.Abstractions.SimulationEventKind.Impact);
            }
        }
    }

    [Fact]
    public async Task ProductionResponseAndDiagnosticProjectionPreserveObservedStateAndExactIdentities()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        await transport.Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f)));
        var response = transport.Client.Observation.Query(transport.Client.Observation.Session, WorkshopObservationQuery.Committed).Value;
        // Story 11.1a: one prismatic and one revolute drive slot, the revolute with the lower identity (slots order by kind first).
        ActuatorDriveRead[] drives =
        [
            new(SupplyConsumer.Prismatic(new(9007199254740983)), new(9007199254740981), true, true, .5f, -.25f, 0f, 1.55f),
            new(SupplyConsumer.Revolute(new(9007199254740979)), new(9007199254740977), false, false, 7.5f, 6f, -MathF.PI, MathF.PI)
        ];
        PrismaticRetentionRead[] retentions =
        [
            new(new(9007199254741001), new(9007199254741003), new(9007199254741005), CuriousContraptions.Abstractions.Mechanical.RetentionMode.Retained,
                CuriousContraptions.Abstractions.Mechanical.RetentionPhase.Armed, .4f, 12.8f, 13f, .2f, -15f, 15.5f, .5f, -.25f, null),
            new(new(9007199254741007), new(9007199254741009), new(9007199254741011), CuriousContraptions.Abstractions.Mechanical.RetentionMode.Releasing,
                CuriousContraptions.Abstractions.Mechanical.RetentionPhase.Blocked, .2f, 3.2f, 12.8f, 9.6f, -14f, 14.25f, .75f, -.5f,
                CuriousContraptions.Abstractions.Mechanical.RetentionRequestResult.Released)
        ];
        var pres = new PhysicsPresentationRead(drives, response.Read.Presentation.Loads.ToArray(),
            response.Read.Presentation.Logic.ToArray(), response.Read.Presentation.Ropes.ToArray(), [new(new(9007199254740991), 1.25f, 3.125f)],
            [new(new(9007199254740989), .375f)], retentions: retentions);
        var read = response.Read with { Epoch = new(9007199254740993), Tick = new(9007199254740995),
            Captures = new([new(new(9007199254740997), new(9007199254740999), CaptureLatchPhase.Latched, 23, .5f)]),
            Presentation = pres };
        using var projected = WorkshopObservationProjection.Response<ExternalObject>(RuntimeTestServices.Core.Presentation, response with { Read = read, Sequence = new(ulong.MaxValue) });
        Assert.Equal("18446744073709551615", projected.Fields["sequence"]);
        Assert.Equal("9007199254740993", projected.Fields["epoch"]);
        Assert.Equal((int)WorkshopSimulationPhase.Building, projected.Fields["phase"]);
        var guide = Assert.Single(Assert.IsType<ExternalObject>(projected.Fields["guides"]).Items);
        Assert.Equal("9007199254740991", guide.Fields["guide"]);
        Assert.Equal(1.25f, guide.Fields["travel"]);
        Assert.Equal(3.125f, guide.Fields["angle"]);
        var actuators = Assert.IsType<ExternalObject>(projected.Fields["actuators"]).Items;
        // The projected kinds are the literal values the TypeScript SupplyConsumerKind declares: PrismaticDrive 0, RevoluteDrive 1.
        Assert.Equal([(0, "9007199254740983", "9007199254740981", true), (1, "9007199254740979", "9007199254740977", false)],
            actuators.Select(row => ((int)row.Fields["kind"]!, (string)row.Fields["joint"]!, (string)row.Fields["owner"]!, (bool)row.Fields["supplyClosed"]!)));
        var surface = Assert.Single(Assert.IsType<ExternalObject>(projected.Fields["surfaces"]).Items);
        Assert.Equal("9007199254740989", surface.Fields["frame"]);
        Assert.Equal(.375f, surface.Fields["deflection"]);
        var projectedRetentions = Assert.IsType<ExternalObject>(projected.Fields["retentions"]).Items;
        Assert.Equal(2, projectedRetentions.Count);
        Assert.Equal("9007199254741001", projectedRetentions[0].Fields["id"]);
        Assert.Equal("9007199254741003", projectedRetentions[0].Fields["owner"]);
        Assert.Equal("9007199254741005", projectedRetentions[0].Fields["coordinate"]);
        Assert.Equal((int)CuriousContraptions.Abstractions.Mechanical.RetentionMode.Retained, projectedRetentions[0].Fields["mode"]);
        Assert.Equal((int)CuriousContraptions.Abstractions.Mechanical.RetentionPhase.Armed, projectedRetentions[0].Fields["phase"]);
        Assert.Equal(.4f, projectedRetentions[0].Fields["compression"]);
        Assert.Equal(12.8f, projectedRetentions[0].Fields["potential"]);
        Assert.Equal(13f, projectedRetentions[0].Fields["acceptedElasticEnergy"]);
        Assert.Equal(.2f, projectedRetentions[0].Fields["releasedElasticEnergy"]);
        Assert.Equal(-15f, projectedRetentions[0].Fields["windingWork"]);
        Assert.Equal(15.5f, projectedRetentions[0].Fields["positiveWindingTransfer"]);
        Assert.Equal(.5f, projectedRetentions[0].Fields["contactWork"]);
        Assert.Equal(-.25f, projectedRetentions[0].Fields["gravityWork"]);
        Assert.False(projectedRetentions[0].Fields.ContainsKey("requestResult"));
        Assert.Equal("9007199254741007", projectedRetentions[1].Fields["id"]);
        Assert.Equal("9007199254741009", projectedRetentions[1].Fields["owner"]);
        Assert.Equal("9007199254741011", projectedRetentions[1].Fields["coordinate"]);
        Assert.Equal((int)CuriousContraptions.Abstractions.Mechanical.RetentionMode.Releasing, projectedRetentions[1].Fields["mode"]);
        Assert.Equal((int)CuriousContraptions.Abstractions.Mechanical.RetentionPhase.Blocked, projectedRetentions[1].Fields["phase"]);
        Assert.Equal(.2f, projectedRetentions[1].Fields["compression"]);
        Assert.Equal(3.2f, projectedRetentions[1].Fields["potential"]);
        Assert.Equal(12.8f, projectedRetentions[1].Fields["acceptedElasticEnergy"]);
        Assert.Equal(9.6f, projectedRetentions[1].Fields["releasedElasticEnergy"]);
        Assert.Equal(-14f, projectedRetentions[1].Fields["windingWork"]);
        Assert.Equal(14.25f, projectedRetentions[1].Fields["positiveWindingTransfer"]);
        Assert.Equal(.75f, projectedRetentions[1].Fields["contactWork"]);
        Assert.Equal(-.5f, projectedRetentions[1].Fields["gravityWork"]);
        Assert.Equal((int)CuriousContraptions.Abstractions.Mechanical.RetentionRequestResult.Released, projectedRetentions[1].Fields["requestResult"]);
        var capture = Assert.Single(Assert.IsType<ExternalObject>(projected.Fields["captures"]).Items);
        Assert.Equal("9007199254740997", capture.Fields["sensor"]);
        Assert.Equal((int)CaptureLatchPhase.Latched, capture.Fields["phase"]);
        Assert.Equal(23u, capture.Fields["ordinal"]);
        Assert.Equal(.5f, capture.Fields["eventPhase"]);
        var body = Assert.IsType<ExternalObject>(projected.Fields["bodies"]).Items[0];
        Assert.Equal(read.Bodies[0].Body.Local.X, Assert.IsType<ExternalObject>(body.Fields["local"]).Fields["x"]);
        var sample = new WorkshopTraceSample(read.Epoch, read.Tick, read.Bodies, read.Captures);
        var record = new WorkshopCaptureDiagnostic(WorkshopCaptureKind.Pose, WorkshopCaptureStage.Chunk, new(101, 206), ulong.MaxValue, read.Epoch,
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)), TraceEnd.Reset, TraceTimingStatus.Incomplete,
            1, 1, 0, 1, 0, null, [sample], []);
        using var diagnostic = WorkshopObservationProjection.Diagnostic<ExternalObject>(RuntimeTestServices.Core.Presentation, record);
        Assert.Equal("18446744073709551615", diagnostic.Fields["identity"]);
        var projectedSample = Assert.Single(Assert.IsType<ExternalObject>(diagnostic.Fields["samples"]).Items);
        Assert.Equal(["bodies", "captures", "epoch", "tick"], projectedSample.Fields.Keys.Order().ToArray());
        Assert.Equal("9007199254740995", projectedSample.Fields["tick"]);
        var clock = new ClockLateRenewalDiagnostic(WorkshopRuntimeRole.Simulation, ulong.MaxValue, 7, 2, new(12),
            new(-9007199254740999, -9007199254740993), new(9007199254740993, 9007199254740999), null, ulong.MaxValue);
        using var clockDto = WorkshopObservationProjection.Diagnostic<ExternalObject>(RuntimeTestServices.Core.Presentation, clock);
        Assert.Equal("-9007199254740999", Assert.IsType<ExternalObject>(clockDto.Fields["retained"]).Fields["lower"]);
        Assert.Equal("9007199254740999", Assert.IsType<ExternalObject>(clockDto.Fields["fresh"]).Fields["upper"]);
        Assert.Equal("18446744073709551615", clockDto.Fields["count"]);
    }

    internal sealed class ExternalObject : IWorkshopObservationObject<ExternalObject>
    {
        public Dictionary<string, object?> Fields { get; } = new();
        public List<ExternalObject> Items { get; } = [];
        public static ExternalObject Object() => new();
        public static ExternalObject Array() => new();
        public void Push(ExternalObject value) => Items.Add(value);
        public void SetProperty(string name, ExternalObject value) => Fields.Add(name, value);
        public void SetProperty(string name, string? value) => Fields.Add(name, value);
        public void SetProperty(string name, bool value) => Fields.Add(name, value);
        public void SetProperty(string name, int value) => Fields.Add(name, value);
        public void SetProperty(string name, uint value) => Fields.Add(name, value);
        public void SetProperty(string name, float value) => Fields.Add(name, value);
        public void SetMilliseconds(double value) => Fields.Add("milliseconds", value);
        public void Dispose() { }
    }
}
