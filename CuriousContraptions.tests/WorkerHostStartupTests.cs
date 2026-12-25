using System.Diagnostics;
using System.Text.Json;
using System.Reflection;
using System.Runtime.Loader;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Tests;

public sealed class WorkerHostStartupTests
{
    private static readonly string[] UnexpectedKeys = ["unexpected"];
    private static readonly string[] OtherKeys = ["another"];
    private static readonly int[] SurvivingPhysicalPublications = [0, 2, 3];
    [Fact]
    public void ActualWorkerMetadataPrecedesHostInitializationAndHostRefusalsRemainUsable()
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = output.Parent!.Name;
        var assembly = Assembly.LoadFrom(Path.Combine(twodog.Engine.ResolveProjectDir(),
            "CuriousContraptions.Simulation", "bin", configuration, output.Name, "browser-wasm",
            "CuriousContraptions.Simulation.dll"));
        var host = assembly.GetType("CuriousContraptions.Simulation.Program", throwOnError: true)!;
        object? Invoke(string member, params object?[] arguments) =>
            host.GetMethod(member, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

        Assert.Equal((int)WorkshopBuild.CaptureMode, Assert.IsType<int>(Invoke("CaptureMode")));
        var notInitialized = Assert.Throws<TargetInvocationException>(() =>
            Invoke("RejectUnknownEnvelope", (object)UnexpectedKeys));
        Assert.IsType<InvalidOperationException>(notInitialized.InnerException);
        Invoke("InitializeHost");
        Assert.Equal("Unsupported worker envelope: unexpected",
            Assert.IsType<string>(Invoke("RejectUnknownEnvelope", (object)UnexpectedKeys)));
        var duplicate = Assert.Throws<TargetInvocationException>(() => Invoke("InitializeHost"));
        Assert.IsType<InvalidOperationException>(duplicate.InnerException);
        Assert.Equal("Unsupported worker envelope: another",
            Assert.IsType<string>(Invoke("RejectUnknownEnvelope", (object)OtherKeys)));
        Assert.Equal((int)WorkshopBuild.CaptureMode, Assert.IsType<int>(Invoke("CaptureMode")));
    }

    [Fact]
    public async Task ManagedNoWritePublicationKeepsItsCommittedPredecessorInTheEmittedWorker()
    {
        using var driver = new WorkshopActivationAnimationTests.NativeClient();
        var initial = driver.LatestWorkerRead;
        var poseOwner = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner, initial.Sequence.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner.AsSpan(8), initial.Read.Epoch.Value);
        Assert.True((await driver.Client.Execute(WorkshopCommandKind.Run)).Applicable);
        var rows = new List<WorkshopPhysicalPublication>();
        driver.PhysicalPublication = rows.Add;
        await driver.Advance(3);
        driver.CorruptNextPhysicalCandidate = _ => throw new WorkshopStorageException("Native tick storage refused.");
        var capacity = await driver.AdvanceFault();
        driver.DeliverRead(capacity);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), capacity.Result);
        Assert.Equal(4, rows.Count);
        Assert.All(rows.Take(3), row =>
        {
            Assert.True(row.Committed);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), row.Response.Result);
        });
        Assert.False(rows[3].Committed);
        Assert.Equal(rows[2].Response.Read.Tick, rows[3].Response.Read.Tick);
        Assert.Equal(rows[2].Response.Read.PhysicalRevision, rows[3].Response.Read.PhysicalRevision);
        byte[]? pausePrepare = null;
        driver.BeforeNextPrepare = bytes => pausePrepare = bytes.ToArray();
        var pause = await driver.Client.Execute(WorkshopCommandKind.Pause);
        Assert.True(pause.Applicable);
        var control = Assert.IsType<byte[]>(pausePrepare);
        Assert.Equal(pause.Response.Projection, WorkshopScheduleWire.ReadHeader(control).Projection);

        var delivered = await ReplayEgress("replayManagedPhysicalEgress", new
        {
            rows = EgressRows(rows),
            poseOwner = Convert.ToHexString(poseOwner),
            control = Convert.ToHexString(control)
        });
        var codecs = RuntimeTestServices.Core.Codecs;
        Assert.Equal(4, delivered.Length);
        foreach (var (publication, index) in delivered.Take(3).Zip(SurvivingPhysicalPublications))
        {
            var expected = rows[index].Response;
            Assert.Equal(2, publication.Length);
            var route = Convert.FromHexString(publication[0]);
            Assert.Equal(expected.Session, new RuntimeSessionId(
                BinaryPrimitives.ReadUInt64LittleEndian(route), BinaryPrimitives.ReadUInt64LittleEndian(route.AsSpan(8))));
            Assert.Equal(expected.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(route.AsSpan(16)));
            var actual = codecs.Commands.DecodeResponse(Convert.FromHexString(publication[1]));
            Assert.Equal(expected.Session, actual.Session);
            Assert.Equal(expected.Publication, actual.Publication);
            Assert.Equal(expected.Result, actual.Result);
            Assert.Equal(expected.Phase, actual.Phase);
            Assert.Equal(expected.Read.Tick, actual.Read.Tick);
            Assert.Equal(expected.Read.PhysicalRevision, actual.Read.PhysicalRevision);
        }
        var deliveredControl = Convert.FromHexString(Assert.Single(delivered[3]));
        Assert.Equal(pause.Response.Projection, WorkshopScheduleWire.ReadHeader(deliveredControl).Projection);
    }

    private static object EgressRows(IEnumerable<WorkshopPhysicalPublication> rows) =>
        rows.Select(row => new
        {
            response = Convert.ToHexString(row.Read),
            identity = Convert.ToHexString(row.Identity),
            pose = Convert.ToHexString(row.Pose),
            committed = row.Committed
        });

    internal static async Task<byte[]> ReplayRegisteredPauseEgress(WorkshopPhysicalPublication packet, IReadOnlyList<byte[]> controls,
        byte[] command, string ready, byte[] response, byte[] sequence, bool observationPending, bool requiresEarlierRead)
    {
        var poseOwner = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner, packet.Response.Projection.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner.AsSpan(8), packet.Response.Read.Epoch.Value);
        var delivered = await ReplayEgress("replayManagedPauseEgress", new
        {
            rows = EgressRows([packet]),
            poseOwner = Convert.ToHexString(poseOwner),
            poseBodies = packet.Response.Read.Bodies.Count,
            command = Convert.ToHexString(command),
            ready,
            controls = controls.Select(value => Convert.ToHexString(value)),
            reservation = new
            {
                response = Convert.ToHexString(response), identity = Convert.ToHexString(sequence),
                observationPending, requiresEarlierRead
            }
        });
        Assert.Equal(4, delivered.Length);
        var read = WorkshopWireFlatBuffers.DecodeResponse(Convert.FromHexString(delivered[0][1]));
        var receipt = Convert.FromHexString(delivered[0][0]);
        Assert.Equal(packet.Response.Session, new RuntimeSessionId(BinaryPrimitives.ReadUInt64LittleEndian(receipt),
            BinaryPrimitives.ReadUInt64LittleEndian(receipt.AsSpan(8))));
        Assert.Equal(packet.Response.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(receipt.AsSpan(16)));
        Assert.Equal(packet.Response.Session, read.Session);
        Assert.Equal(packet.Response.Projection, read.Projection);
        Assert.Equal(packet.Response.Cadence, read.Cadence);
        Assert.Equal(packet.Response.Publication, read.Publication);
        Assert.Equal(packet.Response.Read.PhysicalRevision, read.Read.PhysicalRevision);
        Assert.Equal(packet.Response.Read.Capture, read.Read.Capture);
        Assert.Equal(ScheduleControlKind.Prepare, ReadControl(1).Kind);
        Assert.Equal(ScheduleControlKind.Commit, ReadControl(2).Kind);
        Assert.Equal(WorkshopScheduleWire.ReadHeader(controls[0]), ReadControl(1));
        Assert.Equal(WorkshopScheduleWire.ReadHeader(controls[1]), ReadControl(2));

        var terminal = Convert.FromHexString(delivered[3][1]);
        var actual = WorkshopWireFlatBuffers.DecodeResponse(terminal);
        var expected = WorkshopWireFlatBuffers.DecodeResponse(response);
        Assert.Equal(expected.Sequence.Value, BinaryPrimitives.ReadUInt64LittleEndian(Convert.FromHexString(delivered[3][0])));
        Assert.Equal(expected.Sequence, actual.Sequence);
        Assert.Equal(expected.Session, actual.Session);
        Assert.Equal(expected.Cadence, actual.Cadence);
        Assert.Equal(expected.Read.Epoch, actual.Read.Epoch);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), actual.Result);
        Assert.Equal(WorkshopSimulationPhase.Paused, actual.Phase);
        Assert.Equal(ReadControl(2).Projection, actual.Projection);
        Assert.Equal(read.Read.Tick, actual.Read.Tick);
        Assert.Equal(read.Read.PhysicalRevision, actual.Read.PhysicalRevision);
        Assert.Equal(read.Read.Capture, actual.Read.Capture);
        Assert.Equal(expected.Read.Revision, actual.Read.Revision);
        return terminal;

        ScheduleControlHeader ReadControl(int index) =>
            WorkshopScheduleWire.ReadHeader(Convert.FromHexString(Assert.Single(delivered[index])));
    }

    private static async Task<string[][]> ReplayEgress(string replay, object input)
    {
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = twodog.Engine.ResolveProjectDir() };
        start.ArgumentList.Add("--experimental-vm-modules");
        start.ArgumentList.Add("--input-type=module");
        start.ArgumentList.Add("--eval");
        start.ArgumentList.Add("import { readFileSync } from 'node:fs'; " +
            $"import {{ {replay} }} from './.runtime-build/tools/runtime/event-worker-harness.js'; " +
            $"await {replay}(JSON.parse(readFileSync(0, 'utf8')));");
        using var node = Process.Start(start) ?? throw new InvalidOperationException("Node could not be started.");
        var cancellation = TestContext.Current.CancellationToken;
        await node.StandardInput.WriteAsync(JsonSerializer.Serialize(input));
        node.StandardInput.Close();
        var stderr = node.StandardError.ReadToEndAsync(cancellation);
        var stdout = node.StandardOutput.ReadToEndAsync(cancellation);
        await node.WaitForExitAsync(cancellation).WaitAsync(TimeSpan.FromSeconds(30), cancellation);
        Assert.True(node.ExitCode == 0, await stderr);
        return JsonSerializer.Deserialize<string[][]>(await stdout)!;
    }

    public enum TerminalBarrier { FaultedReset, AppliedCancel, MaximumAuthority }

    [Theory]
    [InlineData(TerminalBarrier.FaultedReset)]
    [InlineData(TerminalBarrier.AppliedCancel)]
    [InlineData(TerminalBarrier.MaximumAuthority)]
    public async Task ManagedTerminalBarriersPreserveEarlierReadThroughEmittedEgress(TerminalBarrier barrier)
    {
        using var driver = new WorkshopActivationAnimationTests.NativeClient();
        var client = driver.Client;
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var rows = new List<WorkshopPhysicalPublication>();
        driver.PhysicalPublication = rows.Add;
        await driver.Advance(1);
        await driver.AdvanceWithoutDelivery();
        var earlier = driver.LatestWorkerRead;
        var poseOwner = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner, rows[0].Response.Projection.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(poseOwner.AsSpan(8), earlier.Read.Epoch.Value);
        var reservations = new List<(byte[] Response, byte[] Sequence, bool ObservationPending, bool RequiresEarlierRead)>();
        driver.TerminalReservation = Record;
        var ordinary = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), ordinary.Response.Result);
        Assert.False(Assert.Single(reservations).RequiresEarlierRead);

        var expected = barrier switch
        {
            TerminalBarrier.FaultedReset => await FaultedResetWithEarlierRead(driver, earlier),
            TerminalBarrier.AppliedCancel => await CancelHeldResetWithEarlierRead(driver, earlier),
            _ => await MaximumAuthorityAtReservationBoundary(driver, earlier, new(ordinary.Response.Sequence.Value + 1), Record)
        };
        Assert.Equal(2, reservations.Count);
        Assert.True(reservations[1].RequiresEarlierRead);
        var delivered = await ReplayEgress("replayManagedOrderedEgress", new
        {
            rows = EgressRows(rows),
            poseOwner = Convert.ToHexString(poseOwner),
            reservations = reservations.Select(reservation => new
            {
                response = Convert.ToHexString(reservation.Response), identity = Convert.ToHexString(reservation.Sequence),
                observationPending = reservation.ObservationPending, requiresEarlierRead = reservation.RequiresEarlierRead
            })
        });
        var before = WorkshopWireFlatBuffers.DecodeResponse(Convert.FromHexString(delivered[0][1]));
        Assert.Equal(ordinary.Response.Sequence, before.Sequence);
        Assert.Equal(ordinary.Response.Result, before.Result);
        var published = WorkshopWireFlatBuffers.DecodeResponse(Convert.FromHexString(delivered[1][1]));
        Assert.Equal(earlier.Publication, published.Publication);
        Assert.Equal(earlier.Read.Tick, published.Read.Tick);
        Assert.Equal(earlier.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(Convert.FromHexString(delivered[1][0]).AsSpan(16)));
        var terminal = WorkshopWireFlatBuffers.DecodeResponse(Convert.FromHexString(delivered[2][1]));
        Assert.Equal(expected.Sequence, terminal.Sequence);
        Assert.Equal(expected.Sequence.Value, BinaryPrimitives.ReadUInt64LittleEndian(Convert.FromHexString(delivered[2][0])));
        Assert.Equal(expected.Result, terminal.Result);
        Assert.Equal(expected.Phase, terminal.Phase);
        Assert.Equal(expected.Read.Revision, terminal.Read.Revision);

        void Record(byte[] response, byte[] sequence, bool observationPending, bool requiresEarlierRead) =>
            reservations.Add((response, sequence, observationPending, requiresEarlierRead));
    }

    private static async Task<WorkshopResponse> FaultedResetWithEarlierRead(WorkshopActivationAnimationTests.NativeClient driver,
        WorkshopResponse earlier)
    {
        driver.CorruptNextPhysicalCandidate = bytes =>
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), ulong.MaxValue);
        driver.BeforeTerminalIngress = response =>
        {
            Assert.Equal(WorkshopCommandOutcome.Faulted, response.Result.Outcome);
            driver.DeliverRead(earlier);
            return Task.CompletedTask;
        };
        var client = driver.Client;
        var fault = await client.Execute(WorkshopCommandKind.Reset);
        driver.BeforeTerminalIngress = null;
        driver.TerminalReservation = null;
        Assert.True(fault.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), fault.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, fault.Response.Phase);
        Assert.Equal(earlier.Read.Revision, fault.Response.Read.Revision);
        var repeated = earlier with { Phase = WorkshopSimulationPhase.Faulted, Publication = new(earlier.Publication.Value + 1),
            Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.Capacity) };
        Assert.Throws<ArgumentException>(() => driver.DeliverRead(repeated));
        var memory = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), memory.Response.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, memory.Response.Phase);
        Assert.NotNull(memory.Response.Memory);
        return fault.Response;
    }

    private static async Task<WorkshopResponse> CancelHeldResetWithEarlierRead(WorkshopActivationAnimationTests.NativeClient driver,
        WorkshopResponse earlier)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.BeforeWorkerPrepared = _ =>
        {
            reached.TrySetResult();
            return new(hold.Task);
        };
        var client = driver.Client;
        var reset = client.Execute(WorkshopCommandKind.Reset);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            await reached.Task.WaitAsync(timeout, cancellation);
            Assert.False(reset.IsCompleted);
            var target = client.Pending!.Value;
            driver.BeforeTerminalIngress = response =>
            {
                Assert.Equal(WorkshopCommandOutcome.Applied, response.Result.Outcome);
                driver.DeliverRead(earlier);
                return Task.CompletedTask;
            };
            var cancelled = await client.CancelPending().WaitAsync(timeout, cancellation);
            driver.BeforeTerminalIngress = null;
            driver.TerminalReservation = null;
            hold.SetResult();
            var exact = await reset.WaitAsync(timeout, cancellation);
            Assert.Equal(target.Sequence, exact.Response.Sequence);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), exact.Response.Result);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancelled.Response.Result);
            Assert.Equal(earlier.Read.Revision.Value + 1, cancelled.Response.Read.Revision.Value);
            Assert.Equal(earlier.Read.Tick, cancelled.Response.Read.Tick);
            return cancelled.Response;
        }
        finally { hold.TrySetResult(); }
    }

    private static async Task<WorkshopResponse> MaximumAuthorityAtReservationBoundary(
        WorkshopActivationAnimationTests.NativeClient driver, WorkshopResponse committed, CommandSequence sequence,
        Action<byte[], byte[], bool, bool> reserve)
    {
        const WorkshopCommandKind kind = WorkshopCommandKind.Pause;
        const WorkshopSimulationPhase running = WorkshopSimulationPhase.Running;
        var maximum = committed.Read with { Revision = new(ulong.MaxValue) };
        var submaximum = new AuthorityRevision(ulong.MaxValue - 1);
        var terminal = WorkshopSimulation.StageRevisionCommand(kind, running, maximum.Revision,
            busy: false, operationAvailable: true, out var fault, out _);
        var projected = Assert.IsType<WorkshopSimulation.AuthorityFault>(fault);
        var faulted = projected.Phase;
        Assert.Equal(WorkshopSimulationPhase.Faulted, faulted);
        Assert.Equal(WorkshopRejection.IdentityExhausted, projected.Reason);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), terminal!.Value.Result);
        Assert.Equal(WorkshopCommandEffect.AuthorityExhausted, terminal.Value.Effect);

        var endpoint = committed with { Sequence = new(sequence.Value + 1), Kind = WorkshopResponseKind.Acknowledgement,
            Publication = default, Read = maximum, Phase = faulted };
        var packet = WorkshopCommandExecutor.ReserveTerminal(kind, terminal.Value, endpoint, (seq, phase, bytes, order) =>
        {
            Assert.Equal(faulted, phase);
            Assert.False(order.WritesAuthority);
            order.Reserve(seq, bytes, observationPending: false, reserve);
        });
        CheckNonFaultTerminal(WorkshopSimulationPhase.Paused, maximum.Revision, true, WorkshopRejection.WrongPhase);
        CheckNonFaultTerminal(running, submaximum, false, WorkshopRejection.IdentityExhausted);
        driver.TerminalReservation = null;
        driver.DeliverRead(committed);
        try
        {
            await RefuseSubmaximumAuthorityAcknowledgement(driver, committed, sequence, submaximum);
            return await TakeMaximumAuthorityAcknowledgement(driver, committed, packet, endpoint.Sequence);
        }
        finally { driver.RetireTransport("Staged authority proof retired its independently driven reservations."); }

        void CheckNonFaultTerminal(WorkshopSimulationPhase predecessor, AuthorityRevision revision, bool operationAvailable, WorkshopRejection reason)
        {
            var refused = WorkshopSimulation.StageRevisionCommand(kind, predecessor, revision,
                busy: false, operationAvailable, out var projectedFault, out _);
            Assert.Null(projectedFault);
            byte[] bytes = WorkshopCommandExecutor.ReserveTerminal(kind, refused!.Value,
                endpoint with { Phase = predecessor, Read = maximum with { Revision = revision } },
                (_, reported, _, order) =>
                {
                    Assert.Equal(predecessor, reported);
                    Assert.False(order.EntersFault);
                    Assert.False(order.WritesAuthority);
                });
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, reason),
                WorkshopWireFlatBuffers.DecodeResponse(bytes).Result);
        }
    }

    private static (BrowserWorkshopClient.CommandDelivery Delivery, BrowserWorkshopClient.AcknowledgementOwner Owner) StagedPause(
        BrowserWorkshopClient client, WorkshopResponse physical, CommandSequence sequence, AuthorityRevision revision, AuthorityRevision witnessRevision)
    {
        var command = new WorkshopCommand(sequence, WorkshopCommandKind.Pause, physical.Read.Epoch, default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: physical.Session, Cadence: physical.Cadence, Projection: physical.Projection);
        var delivery = new BrowserWorkshopClient.CommandDelivery(command, null, 0);
        var snapshot = client.CaptureAcknowledgementOwner(delivery);
        var read = snapshot.Read!.Value;
        // Preserve the installed scene and timed physical endpoint while staging the exact finite authority input.
        var holder = read with { Latest = read.Latest with { Revision = revision }, Witness = read.Witness with { Revision = witnessRevision } };
        return (delivery, snapshot with { Read = holder });
    }

    private static async Task RefuseSubmaximumAuthorityAcknowledgement(
        WorkshopActivationAnimationTests.NativeClient driver, WorkshopResponse physical, CommandSequence sequence, AuthorityRevision revision)
    {
        var client = driver.Client;
        var (delivery, owner) = StagedPause(client, physical, sequence, revision, revision);
        var command = delivery.Command;
        var holder = owner.Read!.Value;
        var phase = owner.Phase;
        var ordered = holder.Latest;
        var before = client.Observation.Query(physical.Session, WorkshopObservationQuery.Committed).Value;
        Assert.Equal(WorkshopSimulationPhase.Running, phase);
        Assert.Equal(phase, before.Phase);
        Assert.Equal(physical.Read.Capture, holder.Witness.Capture);
        Assert.Equal(physical.Read.Capture, ordered.Capture);
        Assert.Equal(revision, holder.Witness.Revision);
        var prior = LastCommandReceipt(client);
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(key, sequence.Value);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.NextAcknowledgementArrival = arrived;
        driver.HoldNextAcknowledgement = true;
        var exhausted = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted);
        driver.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(sequence, actual.Sequence);
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), actual.Result);
            Assert.Equal(physical.Session, actual.Session);
            Assert.Equal(physical.Cadence, actual.Cadence);
            Assert.Equal(physical.Projection, actual.Projection);
            Assert.Equal(physical.Read.Capture, actual.Read.Capture);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with
                { Phase = WorkshopSimulationPhase.Faulted, Read = actual.Read with { Revision = revision }, Result = exhausted });
        };
        var send = driver.Send(1, WorkshopWireFlatBuffers.EncodeCommand(command with { Kind = WorkshopCommandKind.ObserveMemory }), key, () =>
        {
            var decoded = WorkshopWireFlatBuffers.DecodeResponse(driver.EventBytes(1));
            var received = driver.EventTime(1);
            Assert.Equal(revision, decoded.Read.Revision);
            Assert.Equal(WorkshopSimulationPhase.Faulted, decoded.Phase);
            Assert.Equal(exhausted, decoded.Result);
            Assert.True(WorkshopCommandResultRules.MatchesFaultedRead(command, decoded, physical.Session,
                holder.Schedule, holder.Latest, holder.Witness));
            var controlPhase = phase;
            var controlRead = ordered;
            var ordinary = client.AdmitAcknowledgementArrival(delivery, owner, decoded with { Phase = controlPhase },
                received, ref controlPhase, ref controlRead);
            Assert.True(ordinary.Publishes);
            Assert.Equal(WorkshopSimulationPhase.Running, ordinary.NextPhase);
            Assert.Equal(revision, controlRead.Revision);
            Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgementArrival(delivery, owner,
                decoded, received, ref phase, ref ordered));
        });

        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            Assert.Same(arrived.Task, await Task.WhenAny(arrived.Task, send).WaitAsync(timeout, cancellation));
            Assert.False(send.IsCompleted);
            AssertUnchanged();
        }
        finally { if (arrived.Task.IsCompletedSuccessfully) driver.ReleaseAcknowledgement(); }
        await send.WaitAsync(timeout, cancellation);

        var taken = WorkshopWireFlatBuffers.DecodeResponse(driver.Acknowledgement(1, key));
        Assert.Equal(sequence, taken.Sequence);
        Assert.Equal(exhausted, taken.Result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, taken.Phase);
        Assert.Equal(revision, taken.Read.Revision);
        Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgement(delivery, owner, taken, phase,
            exact =>
            {
                Assert.Equal(sequence, exact);
                driver.CompleteAcknowledgement(1, key);
            }));
        Assert.Throws<InvalidOperationException>(() => driver.Acknowledgement(1, key));
        AssertUnchanged();

        void AssertUnchanged()
        {
            Assert.Equal(WorkshopSimulationPhase.Running, phase);
            Assert.Equal(revision, ordered.Revision);
            Assert.Equal(holder.Latest.Tick, ordered.Tick);
            Assert.Equal(holder.Latest.PhysicalRevision, ordered.PhysicalRevision);
            Assert.Equal(holder.Latest.Capture, ordered.Capture);
            var current = client.Observation.Query(physical.Session, WorkshopObservationQuery.Committed).Value;
            Assert.Equal(before.Phase, current.Phase);
            Assert.Equal(before.Projection, current.Projection);
            Assert.Equal(before.Publication, current.Publication);
            Assert.Equal(before.Read.Revision, current.Read.Revision);
            Assert.Equal(before.Read.Capture, current.Read.Capture);
            Assert.Equal(prior, LastCommandReceipt(client));
            Assert.DoesNotContain(sequence, driver.CompletedAcknowledgements);
        }
    }

    private static async Task<WorkshopResponse> TakeMaximumAuthorityAcknowledgement(
        WorkshopActivationAnimationTests.NativeClient driver, WorkshopResponse physical, byte[] packet, CommandSequence sequence)
    {
        var client = driver.Client;
        var maximumRevision = new AuthorityRevision(ulong.MaxValue);
        var witnessRevision = new AuthorityRevision(ulong.MaxValue - 1);
        var (delivery, owner) = StagedPause(client, physical, sequence, maximumRevision, witnessRevision);
        var command = delivery.Command;
        var holder = owner.Read!.Value;
        var maximum = holder.Latest;
        var witness = holder.Witness;
        Assert.Equal(maximumRevision, maximum.Revision);
        Assert.Equal(witnessRevision, witness.Revision);
        Assert.Equal(physical.Read.Capture, witness.Capture);
        Assert.True((maximum with { Revision = witnessRevision }).HasSameContent(witness));
        VerifyMaximumCannotOwnCancellableTarget(client, command, owner, physical);
        var next = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(physical with
        {
            Publication = new(physical.Publication.Value + 1),
            Phase = WorkshopSimulationPhase.Faulted,
            Read = maximum,
            Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted)
        }));
        Assert.Equal(WorkshopResponseKind.Read, next.Kind);
        Assert.Equal(physical.Session, next.Session);
        Assert.True(holder.Schedule.Owns(next));
        Assert.Equal(WorkshopSimulationPhase.Faulted, next.Phase);
        Assert.Equal(new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted), next.Result);
        Assert.Equal(witness.PhysicalRevision, next.Read.PhysicalRevision);
        Assert.Equal(witness.Capture, next.Read.Capture);
        var physicalCursor = new WorkshopPhysicalPublicationCursor(physical.Publication, witness);
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(key, sequence.Value);
        var prior = LastCommandReceipt(client);
        BrowserWorkshopClient.OrderedAcknowledgement ordered = default;
        var orderedPhase = owner.Phase;
        var orderedRead = maximum;
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.NextAcknowledgementArrival = arrived;
        driver.HoldNextAcknowledgement = true;
        driver.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(sequence, actual.Sequence);
            Assert.Equal(WorkshopRejection.WrongPhase, actual.Result.Reason);
            return packet;
        };
        // The fixture keeps the actual transport lease and committed physical scene. The finite
        // authority boundary is supplied only as immutable input to the staged production transaction.
        var send = driver.Send(1, WorkshopWireFlatBuffers.EncodeCommand(command with { Kind = WorkshopCommandKind.ObserveMemory }), key, () =>
        {
            var decoded = WorkshopWireFlatBuffers.DecodeResponse(driver.EventBytes(1));
            var received = driver.EventTime(1);
            Assert.Equal(maximumRevision, decoded.Read.Revision);
            Assert.True(WorkshopCommandResultRules.MatchesFaultedRead(command, decoded, physical.Session,
                holder.Schedule, maximum, witness));
            var capture = maximum.Capture!.Value;
            var restamped = decoded with { Read = maximum with { Capture = capture with { Time = new(capture.Time.Value + 1) } } };
            Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgementArrival(delivery, owner,
                WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(restamped)), received,
                ref orderedPhase, ref orderedRead));
            var wrongRoute = command with { Projection = new(command.Projection.Value + 1) };
            Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgementArrival(
                new BrowserWorkshopClient.CommandDelivery(wrongRoute, null, 0), owner, decoded, received,
                ref orderedPhase, ref orderedRead));
            var paused = WorkshopSimulationPhase.Paused;
            Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgementArrival(delivery,
                owner with { Phase = paused }, decoded, received, ref paused, ref orderedRead));
            Assert.Equal(owner.Phase, orderedPhase);
            Assert.Equal(WorkshopSimulationPhase.Paused, paused);
            Assert.Equal(maximum.Revision, orderedRead.Revision);
            Assert.Equal(maximum.Capture, orderedRead.Capture);
            var admittedFault = client.StageReadAdmission(holder, orderedPhase, physicalCursor, next, received);
            Assert.Equal(next.Publication, admittedFault.Publication);
            Assert.Equal(witness.Revision, admittedFault.Endpoint.Revision);
            Assert.Equal(witness.PhysicalRevision, admittedFault.Endpoint.PhysicalRevision);
            Assert.Equal(witness.Capture, admittedFault.Endpoint.Capture);
            ordered = client.AdmitAcknowledgementArrival(delivery, owner, decoded, received, ref orderedPhase, ref orderedRead);
        });
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            Assert.Same(arrived.Task, await Task.WhenAny(arrived.Task, send).WaitAsync(timeout, cancellation));
            Assert.False(send.IsCompleted);
            Assert.Equal(WorkshopSimulationPhase.Faulted, ordered.NextPhase);
            Assert.Equal(ordered.NextPhase, orderedPhase);
            Assert.Equal(maximum.Revision, orderedRead.Revision);
            Assert.Throws<ArgumentException>(() =>
                client.StageReadAdmission(holder with { Latest = orderedRead }, orderedPhase, physicalCursor, next, driver.NativeNow()));
            Assert.Equal(WorkshopSimulationPhase.Faulted, orderedPhase);
            Assert.Equal(maximum.Revision, orderedRead.Revision);
            Assert.Equal(maximum.Capture, orderedRead.Capture);
            Assert.Equal(prior, LastCommandReceipt(client));
            Assert.DoesNotContain(sequence, driver.CompletedAcknowledgements);
        }
        finally { if (!send.IsCompleted) driver.ReleaseAcknowledgement(); }

        await send.WaitAsync(timeout, cancellation);
        var taken = WorkshopWireFlatBuffers.DecodeResponse(driver.Acknowledgement(1, key));
        var result = client.AdmitAcknowledgement(delivery, owner, taken, orderedPhase, exact =>
        {
            Assert.Equal(sequence, exact);
            driver.CompleteAcknowledgement(1, key);
        });
        Assert.True(result.Applicable);
        Assert.Equal(taken.Result, result.Response.Result);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), result.Response.Result);
        Assert.Equal(sequence, LastCommandReceipt(client).Sequence);
        Assert.Single(driver.CompletedAcknowledgements, completed => completed == sequence);

        await AdmitFaultPhaseMemory(driver, command, owner with
            { Phase = orderedPhase, Read = owner.Read!.Value with { Latest = orderedRead } }, taken).WaitAsync(timeout, cancellation);
        return taken;
    }

    private static async Task AdmitFaultPhaseMemory(WorkshopActivationAnimationTests.NativeClient driver, WorkshopCommand route,
        BrowserWorkshopClient.AcknowledgementOwner owner, WorkshopResponse taken)
    {
        var client = driver.Client;
        var command = route with { Sequence = new(route.Sequence.Value + 1), Kind = WorkshopCommandKind.ObserveMemory };
        var memory = WorkshopMemoryQuery.Admit(owner.Phase, gpuOperationPending: false, readsReceipted: true);
        var reply = taken with { Sequence = command.Sequence, Result = memory, Memory = WorkshopMemorySampler.Capture() };
        var packet = WorkshopWireFlatBuffers.EncodeResponse(reply);
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(key, command.Sequence.Value);
        var measurable = new BrowserWorkshopClient.CommandDelivery(command, null, owner.ReadOrder);
        var phase = owner.Phase;
        var latest = owner.Read!.Value.Latest;
        driver.TransformNextAcknowledgement = _ => packet;
        await driver.Send(1, WorkshopWireFlatBuffers.EncodeCommand(command), key, () =>
        {
            client.AdmitAcknowledgementArrival(measurable, owner, WorkshopWireFlatBuffers.DecodeResponse(driver.EventBytes(1)),
                driver.EventTime(1), ref phase, ref latest);
        });
        var received = WorkshopWireFlatBuffers.DecodeResponse(driver.Acknowledgement(1, key));
        var nextReceipt = client.AdmitAcknowledgement(measurable, owner, received, phase, exact =>
        {
            Assert.Equal(command.Sequence, exact);
            driver.CompleteAcknowledgement(1, key);
        });
        Assert.True(nextReceipt.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), nextReceipt.Response.Result);
        Assert.NotNull(nextReceipt.Response.Memory);
        Assert.Equal(command.Sequence, LastCommandReceipt(client).Sequence);
        Assert.Equal(command.Sequence, driver.CompletedAcknowledgements[^1]);
    }

    private static void VerifyMaximumCannotOwnCancellableTarget(BrowserWorkshopClient client, WorkshopCommand route,
        BrowserWorkshopClient.AcknowledgementOwner owner, WorkshopResponse physical)
    {
        var pending = new BrowserWorkshopClient.CommandDelivery(route with { Kind = WorkshopCommandKind.Reset }, null, owner.ReadOrder);
        var command = route with { Kind = WorkshopCommandKind.Cancel, Sequence = new(route.Sequence.Value + 1), Target = pending.Identity };
        var cancel = new BrowserWorkshopClient.CommandDelivery(command, null, owner.ReadOrder);
        var prior = LastCommandReceipt(client);
        var arrival = owner with { CancelTarget = pending };
        var response = physical with
        {
            Sequence = command.Sequence, Publication = default, Kind = WorkshopResponseKind.Acknowledgement,
            Read = owner.Read!.Value.Latest, Phase = WorkshopSimulationPhase.Resetting,
            Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted)
        };
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response));
        var phase = arrival.Phase;
        var latest = arrival.Read!.Value.Latest;
        var refusal = Assert.Throws<ArgumentException>(() => client.AdmitAcknowledgementArrival(cancel, arrival, decoded,
            new(response.Read.Capture!.Value.Time.Value), ref phase, ref latest));
        Assert.Equal("Control result cannot be produced for its ordered command route.", refusal.Message);
        Assert.Equal(arrival.Phase, phase);
        Assert.Equal(response.Read.Revision, latest.Revision);
        Assert.Equal(prior, LastCommandReceipt(client));
    }

    private static WorkshopCommandReceipt LastCommandReceipt(BrowserWorkshopClient client) =>
        client.Observation.Receipts(client.Observation.Session, default).Value![^1];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ActualAnimationRecipientOwnsAuthoredPrepareAbortAndFreshInstallation(bool resumeAtLimit, bool terminalStep)
    {
        using var bootstrapHost = new AnimationHost();
        var core = RuntimeTestServices.Core;
        var peer = new WorkshopClockPeer(new(101, 206), new(1), new(0), new(1), new(100_000),
            WorkshopRuntimeRole.Animation);
        Assert.Throws<ArgumentException>(() => bootstrapHost.Bootstrap([]));
        var wrongRole = core.Codecs.Clocks.EncodePeer(peer with { RequesterRole = WorkshopRuntimeRole.Browser });
        Assert.Equal("Wrong Animation bootstrap role.", Assert.Throws<ArgumentException>(() => bootstrapHost.Bootstrap(wrongRole)).Message);
        var bootstrap = core.Codecs.Clocks.EncodePeer(peer);
        bootstrapHost.Bootstrap(bootstrap);
        var replacement = peer with { Session = new(31, 47) };
        Assert.Equal("Animation master cannot be replaced.", Assert.Throws<InvalidOperationException>(
            () => bootstrapHost.Bootstrap(core.Codecs.Clocks.EncodePeer(replacement))).Message);

        byte[] Abort(RuntimeSessionId session, ScheduleControlHeader? proposal = null)
        {
            var codec = core.Codecs.Schedules;
            var bytes = new byte[codec.HeaderBytes + codec.AbortBytes];
            var header = proposal ?? new(ScheduleControlKind.Abort, session, peer.Generation, new(1), new(1),
                WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Animation);
            codec.WriteHeader(header with { Kind = ScheduleControlKind.Abort }, bytes.AsSpan(0, codec.HeaderBytes));
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(codec.HeaderBytes), (uint)WorkshopRejection.Transport);
            return bytes;
        }
        // Original identity passes routing and reaches preparation ownership; replacement never passes routing.
        Assert.Equal("Animation Abort does not own preparation.", Assert.Throws<ArgumentException>(
            () => bootstrapHost.Receive(Abort(peer.Session), new(0))).Message);
        Assert.Equal("Wrong Animation schedule identity or route.", Assert.Throws<ArgumentException>(
            () => bootstrapHost.Receive(Abort(replacement.Session), new(0))).Message);

        const int endpointOffset = WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes;
        // The controls the real Animation worker accepted; a refused control never joins it.
        var accepted = new List<ScheduleControlHeader>();
        byte[]? lastPrepare = null;
        var holdRunTerminal = false;
        var holdFirstRead = false;
        WorkshopPhysicalPublication? queuedTerminal = null, queuedFirstRead = null;
        Action<byte[]>? inspect = null;
        AnimationHost host = null!;
        using var driver = new WorkshopActivationAnimationTests.NativeClient(configureTransport: native =>
        {
            host = native.Animation;
            native.AnimationReadDelivery = packet =>
            {
                var response = packet.Response;
                if (holdRunTerminal && response.Read.Tick.Value == native.Schedule.Settings.RunTickLimit)
                    queuedTerminal = packet;
                else if (holdFirstRead) queuedFirstRead = packet;
                else
                {
                    if (response.Phase == WorkshopSimulationPhase.Completed)
                    {
                        // A publication gap before the completed read is admitted (D12); its endpoint must still match.
                        var changed = response with { Read = response.Read with { Revision = new(response.Read.Revision.Value + 1) } };
                        Assert.Equal("Physical completion must match its unconsumed autonomous Commit.",
                            Assert.Throws<ArgumentException>(() => host.CommittedRead(
                                WorkshopWireFlatBuffers.EncodeResponse(changed), ReceiptTime(native))).Message);
                    }
                    Assert.Equal(CommittedReadAdmission.Adopted, native.DeliverAnimationRead(packet.Read));
                }
            };
            native.AnimationScheduleDelivery = bytes =>
            {
                var header = WorkshopScheduleWire.ReadHeader(bytes);
                if (header.Kind == ScheduleControlKind.Prepare)
                {
                    lastPrepare = bytes.ToArray();
                    inspect?.Invoke(bytes);
                }
                Process(native, bytes);
            };
        });
        if (!resumeAtLimit && !terminalStep) VerifyFirstAdmission(lastPrepare!);
        var retiredIdentity = driver.InstalledScene.Identity;
        var pusher = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("linear_pusher"), new(22), 0f, 5f, 0f, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(18), 3, 7, 0);
        var authoredPredecessor = driver.Committed.Revision;
        inspect = bytes => VerifyUnchangedCadence(bytes, WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset)));
        var authored = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(pusher, battery));
        await driver.Construct(authored);
        authoredPredecessor = driver.Committed.Revision;
        inspect = null;
        var installed = driver.Schedule;
        var releaseCandidate = driver.HoldPreparedCandidate();
        var proposedSettings = installed.Settings with { Simulation = SimulationCadence.Hz60 };
        var proposal = driver.Client.Execute(WorkshopCommandKind.ConfigureCadence, settings: proposedSettings);
        var original = lastPrepare!;
        var originalHeader = WorkshopScheduleWire.ReadHeader(original);
        var endpoint = WorkshopWireFlatBuffers.DecodeResponse(original.AsSpan(endpointOffset));
        Assert.Contains(accepted, item => item.Kind == ScheduleControlKind.Prepare && item.Projection == endpoint.Projection);
        Assert.False(proposal.IsCompleted);

        var malformedAbort = Abort(peer.Session, originalHeader);
        BinaryPrimitives.WriteUInt32LittleEndian(malformedAbort.AsSpan(WorkshopScheduleWire.HeaderBytes), (uint)WorkshopRejection.Capacity);
        Reject(malformedAbort);
        var cancel = await driver.Client.CancelPending();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancel.Response.Result);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), (await proposal).Response.Result);
        releaseCandidate();

        Reject(original);
        Reject(AlterPrepare(original, endpoint with { Projection = new(ulong.MaxValue) }));
        Reject(AlterPrepare(original, endpoint with { Projection = new(ulong.MaxValue), Sequence = new(endpoint.Sequence.Value + 1) }));
        var commit = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
        var retired = WorkshopScheduleRules.Create(endpoint.Scene!.Settings, endpoint.Cadence, endpoint.MasterGeneration,
            installed.MasterNativeOrigin, installed.InstalledAt,
            new(endpoint.Read.Epoch, endpoint.Projection, endpoint.Read.Tick, installed.InstalledAt, WorldPlayback.Building));
        WorkshopScheduleWire.WriteCommit(originalHeader with { Kind = ScheduleControlKind.Commit }, retired, commit);
        Reject(commit);

        inspect = VerifyCanonicalReset;
        var reset = await driver.Client.Execute(WorkshopCommandKind.Reset);
        inspect = null;
        Assert.True(reset.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), reset.Response.Result);
        Assert.Equal(installed.Revision, reset.Response.Cadence);
        Assert.Contains(accepted, item => item.Kind == ScheduleControlKind.Commit && item.Projection == reset.Response.Projection);

        var incumbentScene = driver.InstalledScene;
        var controlsBefore = driver.ScheduleControls.Count;
        driver.RewriteNextDispatch = command => command with
        {
            Scene = CopyScene(command.Scene!, retiredIdentity, proposedSettings, command.Scene!.Presentation)
        };
        var misowned = await driver.Client.Execute(WorkshopCommandKind.ConfigureCadence, settings: proposedSettings);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), misowned.Response.Result);
        Assert.Equal(controlsBefore, driver.ScheduleControls.Count);
        Assert.Equal(incumbentScene.Identity, driver.InstalledScene.Identity);
        driver.RewriteNextDispatch = command => command with { Scene = ForeignDocument(command.Scene!) };
        misowned = await driver.Client.Execute(WorkshopCommandKind.ConfigureCadence, settings: proposedSettings);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), misowned.Response.Result);
        Assert.Equal(controlsBefore, driver.ScheduleControls.Count);

        driver.BeforePrepareEndpoint = (fresh, transition) =>
        {
            Assert.Throws<ArgumentException>(() => driver.DeliverPrepare(fresh with { Cadence = endpoint.Cadence }, transition));
        };
        inspect = bytes =>
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            var scene = actual.Scene!;
            Assert.NotEqual(incumbentScene.Identity, scene.Identity);
            Assert.NotEqual(incumbentScene.Settings, scene.Settings);
            foreach (var identity in new[] { incumbentScene.Identity, retiredIdentity })
            {
                var reused = CopyScene(scene, identity, scene.Settings, scene.Presentation);
                core.Presentation.ValidateAuthoredRead(actual.Read, reused, actual.Read.Epoch);
                Reject(AlterPrepare(bytes, actual with { Scene = reused }), "Authored scene identity does not belong to its schedule command.");
            }
            var foreign = ForeignDocument(scene);
            Assert.Equal(scene.Identity, foreign.Identity);
            Assert.NotEqual(scene.Physics.Document, foreign.Physics.Document);
            core.Presentation.ValidateAuthoredRead(actual.Read, foreign, actual.Read.Epoch);
            Reject(AlterPrepare(bytes, actual with { Scene = foreign }), "Authored scene identity does not belong to its schedule command.");
            Reject(AlterPrepare(bytes, actual with { Read = actual.Read with { Revision = driver.Committed.Revision } }),
                "Animation Prepare authority contradicts its committed command and observed progress.");
        };
        var fresh = await driver.Client.Execute(WorkshopCommandKind.ConfigureCadence, settings: proposedSettings);
        inspect = null;
        Assert.True(fresh.Applicable);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), fresh.Response.Result);
        Assert.NotEqual(incumbentScene.Identity, driver.InstalledScene.Identity);
        Assert.Equal(proposedSettings, driver.InstalledScene.Settings);
        Assert.Equal(fresh.Response.Sequence.Value, driver.InstalledScene.Identity.Value);
        Assert.True(fresh.Response.Cadence.Value > endpoint.Cadence.Value);
        Assert.Contains(accepted, item => item.Kind == ScheduleControlKind.Prepare && item.Projection == fresh.Response.Projection &&
            item.Revision == fresh.Response.Cadence);
        Assert.Contains(accepted, item => item.Kind == ScheduleControlKind.Commit && item.Projection == fresh.Response.Projection);

        var configurePrepare = lastPrepare!;
        var configureEndpoint = WorkshopWireFlatBuffers.DecodeResponse(configurePrepare.AsSpan(endpointOffset));
        var observed = driver.Committed.Revision;
        inspect = bytes =>
        {
            RejectChangedReanchor(bytes);
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            Assert.Equal(fresh.Response.Sequence.Value + 1, actual.Sequence.Value);
            RejectSurplusAuthority(bytes, actual);
        };
        var run = await driver.Client.Execute(WorkshopCommandKind.Run);
        inspect = null;
        Assert.True(run.Applicable);
        await RejectCurrentConfigure(WorkshopSimulationPhase.Running);
        var runPrepare = lastPrepare!;
        var runSeed = WorkshopWireFlatBuffers.DecodeResponse(runPrepare.AsSpan(endpointOffset));
        var early = runSeed with { Sequence = default, Kind = WorkshopResponseKind.AutonomousEndpoint,
            Projection = new(runSeed.Projection.Value + 1), Phase = WorkshopSimulationPhase.Completed };
        Reject(AlterPrepare(runPrepare, early, ScheduleTransition.Completed, driver.Schedule),
            "Animation completion requires the installed Run's committed terminal endpoint.");
        driver.QualifyAnimationClock();
        holdFirstRead = true;
        await driver.Advance(1);
        holdFirstRead = false;
        var firstPacket = Assert.IsType<WorkshopPhysicalPublication>(queuedFirstRead);
        var first = firstPacket.Response;
        RejectRead(first with { Read = FutureCapture(first.Read) }, "Physical capture follows its ordered transport receipt.");
        RejectRead(first with { Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity) },
            "An unsuccessful publication must retain its committed physical endpoint.");
        Assert.Equal(CommittedReadAdmission.Adopted, driver.DeliverAnimationRead(firstPacket.Read));
        driver.CorruptNextPhysicalCandidate = _ => throw new WorkshopStorageException("Native tick storage refused.");
        var capacity = await driver.AdvanceFault();
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), capacity.Result);
        Assert.Equal(WorkshopSimulationPhase.Running, capacity.Phase);
        Assert.Equal(first.Read.Capture, capacity.Read.Capture);
        driver.DeliverRead(capacity);
        observed = driver.Committed.Revision;
        inspect = RejectChangedReanchor;
        Assert.True((await driver.Client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var paused = driver.Committed;
        await RejectCurrentConfigure(WorkshopSimulationPhase.Paused);
        var pausedPublication = capacity with
        {
            Projection = driver.Schedule.World.Epoch, Read = paused, Phase = WorkshopSimulationPhase.Paused,
            Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), Publication = new(capacity.Publication.Value + 1)
        };
        RejectRead(pausedPublication, "Unreachable physical publication result or phase.");
        inspect = bytes =>
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            Reject(AlterPrepare(bytes, actual with { Read = FutureCapture(actual.Read) }),
                "Physical capture follows its ordered transport receipt.");
            var restampedPause = DisableBattery(paused with { Revision = actual.Read.Revision });
            Reject(AlterPrepare(bytes, actual with { Read = restampedPause, SourcePulse = new(paused.Tick.Value) }),
                "Step must install the next committed read of its paused owner.");
            Reject(AlterPrepare(bytes, actual with { Read = actual.Read with { Revision = paused.Revision } }),
                "Animation Prepare authority contradicts its committed command and observed progress.");
            if (!terminalStep) RejectSurplusAuthority(bytes, actual);
        };
        if (terminalStep) await CancelBeforePrepare();
        var step = await driver.Client.Execute(WorkshopCommandKind.Step);
        Assert.Equal(paused.Revision.Value + (terminalStep ? 2UL : 1UL), step.Response.Read.Revision.Value);
        inspect = null;
        Assert.True(step.Applicable);
        Assert.Equal(WorkshopSimulationPhase.Paused, step.Response.Phase);
        Assert.Equal(paused.Tick.Value + 1, step.Response.Read.Tick.Value);
        Assert.Equal(paused.PhysicalRevision.Value + 1, step.Response.Read.PhysicalRevision.Value);
        observed = driver.Committed.Revision;
        inspect = RejectChangedReanchor;
        Assert.True((await driver.Client.Execute(WorkshopCommandKind.Resume)).Applicable);
        inspect = null;
        runPrepare = lastPrepare!;
        var resumed = WorkshopWireFlatBuffers.DecodeResponse(runPrepare.AsSpan(endpointOffset));
        early = resumed with { Sequence = default, Kind = WorkshopResponseKind.AutonomousEndpoint,
            Projection = new(resumed.Projection.Value + 1), Phase = WorkshopSimulationPhase.Completed };
        RejectRead(first with { Projection = resumed.Projection, Publication = new(capacity.Publication.Value + 1) },
            "Successful Running publication must advance its previous physical tick.");
        holdFirstRead = true;
        await driver.Advance(1);
        holdFirstRead = false;
        var resumedPacket = Assert.IsType<WorkshopPhysicalPublication>(queuedFirstRead);
        var resumedRead = resumedPacket.Response;
        Assert.NotEqual(capacity.Projection, resumedRead.Projection);
        // A read not after the last adopted publication is discarded unread (D5), never adopted.
        SupersededRead(resumedRead with { Publication = capacity.Publication });
        Assert.Equal(CommittedReadAdmission.Adopted, driver.DeliverAnimationRead(resumedPacket.Read));
        if (terminalStep)
        {
            await driver.Advance(checked((int)(proposedSettings.RunTickLimit - driver.Committed.Tick.Value - 1)));
            var lastRunningPublication = driver.LatestWorkerRead.Publication;
            Assert.True((await driver.Client.Execute(WorkshopCommandKind.Pause)).Applicable);
            var penultimate = driver.Committed;
            inspect = bytes =>
            {
                var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
                Assert.Equal(WorkshopSimulationPhase.Completed, actual.Phase);
                Assert.Equal(WorkshopResponseKind.Acknowledgement, actual.Kind);
                Assert.Equal(driver.Client.Pending!.Value.Sequence, actual.Sequence);
                Assert.Equal(default, actual.Publication);
                Reject(AlterPrepare(bytes, actual with { Phase = WorkshopSimulationPhase.Paused }),
                    "Step must install the next committed read of its paused owner.");
            };
            var final = await driver.Client.Execute(WorkshopCommandKind.Step);
            Assert.True(final.Applicable);
            Assert.Equal(WorkshopSimulationPhase.Completed, final.Response.Phase);
            Assert.Equal(penultimate.PhysicalRevision.Value + 1, final.Response.Read.PhysicalRevision.Value);
            Assert.Equal(proposedSettings.RunTickLimit, final.Response.Read.Tick.Value);
            Assert.Single(accepted, control => control.Kind == ScheduleControlKind.Prepare && control.Projection == final.Response.Projection);
            Assert.Single(accepted, control => control.Kind == ScheduleControlKind.Commit && control.Projection == final.Response.Projection);
            var falseCompletion = final.Response with
            {
                Kind = WorkshopResponseKind.Read, Sequence = default, Scene = null,
                Publication = new(lastRunningPublication.Value + 1)
            };
            RejectRead(falseCompletion, "Physical completion must match its unconsumed autonomous Commit.");
            Assert.Throws<ArgumentException>(() => driver.DeliverRead(falseCompletion));
            Assert.Equal(final.Response.Projection, driver.Schedule.World.Epoch);
            inspect = null;
            Assert.True((await driver.Client.Execute(WorkshopCommandKind.Reset)).Applicable);
            Assert.True((await driver.Client.Execute(WorkshopCommandKind.Run)).Applicable);
            driver.CorruptNextPhysicalCandidate = bytes =>
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderEpochOffset), driver.Client.Epoch.Value + 1);
            var fault = await driver.AdvanceFault();
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), fault.Result);
            driver.DeliverRead(fault);
            Assert.True(driver.Client.TryRead(out var observedFault));
            Assert.Equal(WorkshopSimulationPhase.Faulted, observedFault.Phase);
            RejectRead(fault with { Publication = new(fault.Publication.Value + 1),
                Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.Capacity) },
                "Physical publication contradicts installed playback.");
            RejectRead(fault with { Publication = new(fault.Publication.Value + 1),
                Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), Phase = WorkshopSimulationPhase.Running },
                "Physical publication contradicts installed playback.");
            return;
        }
        holdRunTerminal = true;
        await driver.Advance(checked((int)(proposedSettings.RunTickLimit - driver.Committed.Tick.Value)));
        var withheldPacket = Assert.IsType<WorkshopPhysicalPublication>(queuedTerminal);
        var withheld = withheldPacket.Response;
        // A latest-only consumer completes from a terminal endpoint it never adopted (ENGINE-ONE-WAY-INSTALL D5, OW-8); the endpoint
        // must still follow the read it did adopt, so a terminal endpoint captured before that read is refused.
        var regressed = early with
        {
            Read = withheld.Read with { Capture = withheld.Read.Capture!.Value with { Time = new(0) } }, SourcePulse = withheld.SourcePulse
        };
        Reject(AlterPrepare(runPrepare, regressed, ScheduleTransition.Completed, driver.Schedule),
            "Animation completion requires the installed Run's committed terminal endpoint.");
        holdRunTerminal = false;
        var restamped = withheld.Read with { PhysicalRevision = new(withheld.Read.PhysicalRevision.Value + 1) };
        RejectRead(withheld with { Read = restamped }, "Response revisions contradict admitted schedule progress.");
        var terminalCapture = withheld.Read.Capture!.Value;
        RejectRead(withheld with { Read = withheld.Read with { Capture = terminalCapture with { Time = new(0) } } },
            "Response precedes its admitted Run tick deadline.");
        RejectRead(withheld with { Phase = WorkshopSimulationPhase.Paused }, "Unreachable physical publication result or phase.");
        RejectRead(withheld with { Result = new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidConstruction),
            Phase = WorkshopSimulationPhase.Faulted }, "Unreachable physical publication result or phase.");
        var currentScene = driver.InstalledScene;
        var foreignScene = CopyScene(currentScene, retiredIdentity, currentScene.Settings, currentScene.Presentation);
        RejectRead(withheld with { Scene = foreignScene }, "Response belongs to another installed read owner.");
        RejectRead(withheld with { Cadence = new(withheld.Cadence.Value + 1) },
            "Response belongs to another installed read owner.");
        SupersededRead(withheld with { Projection = new(withheld.Projection.Value - 1) });
        RejectRead(withheld with { Read = withheld.Read with { Revision = new(withheld.Read.Revision.Value - 1) } },
            "Animation publication regresses committed authority.");
        Assert.Equal(CommittedReadAdmission.Adopted, driver.DeliverAnimationRead(withheldPacket.Read));
        SupersededRead(withheld);
        SupersededRead(withheld with { Read = DisableBattery(withheld.Read) });
        var repeated = withheld with { Publication = new(withheld.Publication.Value + 1), Scene = currentScene };
        RejectRead(repeated, "Successful Running publication must advance its previous physical tick.");
        var shiftedRead = withheld.Read with { Capture = terminalCapture with { Time = new(terminalCapture.Time.Value + 1) } };
        RejectRead(repeated with { Read = shiftedRead }, "Successful Running publication must advance its previous physical tick.");
        var terminal = driver.Committed;
        var lastRealCommand = resumed.Sequence;
        if (resumeAtLimit)
        {
            Assert.True((await driver.Client.Execute(WorkshopCommandKind.Pause)).Applicable);
            observed = driver.Committed.Revision;
            await CancelBeforePrepare();
            inspect = RejectChangedReanchor;
            var resumedAtLimit = await driver.Client.Execute(WorkshopCommandKind.Resume);
            Assert.True(resumedAtLimit.Applicable);
            Assert.Equal(observed.Value + 2, resumedAtLimit.Response.Read.Revision.Value);
            lastRealCommand = resumedAtLimit.Response.Sequence;
        }
        else
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            driver.BeforeWorkerPrepared = _ => new(held.Task);
            var pendingReset = driver.Client.Execute(WorkshopCommandKind.Reset);
            var cancelled = await driver.Client.CancelPending();
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancelled.Response.Result);
            held.SetResult();
            driver.BeforeWorkerPrepared = null;
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled),
                (await pendingReset.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Response.Result);
        }
        var beforeCompletion = driver.Committed;
        Assert.Equal(new SimulationTick(proposedSettings.RunTickLimit), beforeCompletion.Tick);
        Assert.Equal(terminal.Capture, beforeCompletion.Capture);
        Assert.True(beforeCompletion.Revision.Value > terminal.Revision.Value);
        inspect = bytes =>
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            Assert.Equal(WorkshopResponseKind.AutonomousEndpoint, actual.Kind);
            Assert.Equal(default, actual.Sequence);
            Assert.Equal(default, actual.Publication);
            Assert.Equal(beforeCompletion.Revision, actual.Read.Revision);
            Reject(AlterPrepare(bytes, actual with { Kind = WorkshopResponseKind.Acknowledgement, Sequence = new(1) }),
                "Prepared endpoint identity mismatch.");
            var changed = actual.Read with { PhysicalRevision = new(actual.Read.PhysicalRevision.Value + 1) };
            Reject(AlterPrepare(bytes, actual with { Read = changed }),
                "Animation completion requires the installed Run's committed terminal endpoint.");
            Reject(AlterPrepare(bytes, actual with { Read = DisableBattery(actual.Read) }),
                "Animation completion requires the installed Run's committed terminal endpoint.");
            var capture = actual.Read.Capture!.Value;
            var shifted = capture with { Time = new(capture.Time.Value + 1) };
            Reject(AlterPrepare(bytes, actual with { Read = actual.Read with { Capture = shifted } }),
                "Animation completion requires the installed Run's committed terminal endpoint.");
            var regressed = actual.Read with { Revision = new(terminal.Revision.Value - 1) };
            Reject(AlterPrepare(bytes, actual with { Read = regressed }),
                "Animation Prepare authority contradicts its committed command and observed progress.");
        };
        var completion = driver.CompleteRun();
        await completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var completed = WorkshopScheduleWire.ReadHeader(lastPrepare!);
        Assert.Equal(WorldPlayback.Completed, driver.Schedule.World.Playback);
        Assert.Equal(beforeCompletion.Tick, driver.Schedule.World.AnchorTick);
        Assert.Single(accepted, control => control.Kind == ScheduleControlKind.Prepare && control.Projection == completed.Projection);
        Assert.Single(accepted, control => control.Kind == ScheduleControlKind.Commit && control.Projection == completed.Projection);
        var completionRead = driver.LatestWorkerRead;
        Assert.Equal(WorkshopResponseKind.Read, completionRead.Kind);
        Assert.Equal(WorkshopSimulationPhase.Completed, completionRead.Phase);
        Assert.Equal(completed.Projection, completionRead.Projection);
        Assert.Equal(beforeCompletion.Tick, completionRead.Read.Tick);
        var duplicateCompletion = completionRead with { Publication = new(completionRead.Publication.Value + 1) };
        RejectRead(duplicateCompletion, "Physical completion must match its unconsumed autonomous Commit.");
        Assert.Throws<ArgumentException>(() => driver.DeliverRead(duplicateCompletion));
        inspect = bytes =>
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            Assert.Equal(lastRealCommand.Value + (resumeAtLimit ? 1UL : 3UL), actual.Sequence.Value);
            Assert.Equal(beforeCompletion.Revision.Value + 1, actual.Read.Revision.Value);
            RejectSurplusAuthority(bytes, actual);
        };
        Assert.True((await driver.Client.Execute(WorkshopCommandKind.Reset)).Applicable);

        async Task RejectCurrentConfigure(WorkshopSimulationPhase phase)
        {
            var incumbent = driver.Committed;
            driver.HoldNextDispatch = true;
            driver.RewriteNextDispatch = command =>
            {
                var scene = command.Scene!;
                var endpoint = configureEndpoint with
                {
                    Cadence = new(driver.Schedule.Revision.Value + 1), Projection = new(driver.Schedule.World.Epoch.Value + 1),
                    Sequence = command.Sequence, Scene = scene,
                    Read = configureEndpoint.Read with { Revision = new(incumbent.Revision.Value + 1), Capture = incumbent.Capture }
                };
                core.Presentation.ValidateAuthoredRead(endpoint.Read, scene, incumbent.Epoch);
                Reject(AlterPrepare(configurePrepare, endpoint, predecessor: driver.Schedule),
                    "Configure requires an installed Building predecessor.");
                return command;
            };
            var candidate = driver.Client.Execute(WorkshopCommandKind.ConfigureCadence, settings: proposedSettings);
            Assert.False(candidate.IsCompleted);
            driver.ReleaseDispatch();
            var rejected = await candidate;
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), rejected.Response.Result);
            Assert.Equal(phase, rejected.Response.Phase);
        }

        ICompiledScene ForeignDocument(ICompiledScene scene) =>
            WorkshopSceneCompiler.Compile(core, RuntimeTestServices.Bundle, authored with { Settings = scene.Settings },
                new(peer.Session.Low, peer.Session.High + 1), scene.Identity);

        void RejectChangedReanchor(byte[] bytes)
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            Reject(AlterPrepare(bytes, actual with { Read = DisableBattery(actual.Read) }),
                "Animation playback Prepare changes the committed timed endpoint.");
            Reject(AlterPrepare(bytes, actual with { Read = actual.Read with { Revision = observed } }),
                "Animation Prepare authority contradicts its committed command and observed progress.");
        }

        void RejectSurplusAuthority(byte[] bytes, WorkshopResponse actual) =>
            Reject(AlterPrepare(bytes, actual with { Read = actual.Read with { Revision = new(actual.Read.Revision.Value + 1) } }),
                "Animation Prepare authority contradicts its committed command and observed progress.");

        async Task CancelBeforePrepare()
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            driver.BeforeWorkerPrepared = _ =>
            {
                entered.TrySetResult();
                return new(held.Task);
            };
            var controls = driver.ScheduleControls.Count;
            var pending = driver.Client.Execute(WorkshopCommandKind.Reset);
            var timeout = TimeSpan.FromSeconds(5);
            var cancellation = TestContext.Current.CancellationToken;
            try
            {
                await entered.Task.WaitAsync(timeout, cancellation);
                var cancelled = await driver.Client.CancelPending().WaitAsync(timeout, cancellation);
                Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cancelled.Response.Result);
            }
            finally
            {
                driver.BeforeWorkerPrepared = null;
                held.TrySetResult();
            }
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled),
                (await pending.WaitAsync(timeout, cancellation)).Response.Result);
            Assert.Equal(controls, driver.ScheduleControls.Count);
        }

        static WorkshopRead FutureCapture(WorkshopRead read)
        {
            var capture = read.Capture!.Value;
            return read with { Capture = capture with { Time = new(capture.Time.Value + 100_000_000) } };
        }

        void RejectRead(WorkshopResponse read, string reason) =>
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                DeliverRead(read)).Message);

        void SupersededRead(WorkshopResponse read) =>
            Assert.Equal(CommittedReadAdmission.Superseded, DeliverRead(read));

        CommittedReadAdmission DeliverRead(WorkshopResponse read) =>
            host.CommittedRead(WorkshopWireFlatBuffers.EncodeResponse(read), ReceiptTime(driver));

        WorkshopRead DisableBattery(WorkshopRead read)
        {
            Assert.Equal(1, read.Electrical.Count);
            var source = read.Electrical[0];
            Assert.Equal(battery.Id, source.Owner);
            Assert.Equal(ElectricalEnable.Enabled, source.Enabled);
            return read with { Electrical = new([source with { Enabled = ElectricalEnable.Disabled }]) };
        }

        static MonotonicNanoseconds ReceiptTime(WorkshopActivationAnimationTests.NativeClient native) =>
            native.WorkerNow();

        void Process(WorkshopActivationAnimationTests.NativeClient native, byte[] bytes)
        {
            host.Receive(bytes, ReceiptTime(native));
            accepted.Add(WorkshopScheduleWire.ReadHeader(bytes));
        }

        void VerifyFirstAdmission(byte[] original)
        {
            using var first = new AnimationHost();
            first.Bootstrap(bootstrap);
            var initial = WorkshopScheduleWire.ReadHeader(original);
            var firstEndpoint = WorkshopWireFlatBuffers.DecodeResponse(original.AsSpan(endpointOffset));
            var received = new List<ScheduleControlKind>();
            var coordinator = core.Scheduling.CreateInstallation(peer.MasterOrigin, () => new(driver.NativeNow().Value),
                (control, recipient) =>
                {
                    if (recipient != WorkshopRuntimeRole.Animation) return;
                    first.Receive(control, driver.NativeNow());
                    received.Add(WorkshopScheduleWire.ReadHeader(control).Kind);
                });
            var stamped = firstEndpoint with { Read = firstEndpoint.Read with { Revision = new(1) } };
            Assert.Equal("Animation Prepare authority contradicts its committed command and observed progress.",
                Assert.Throws<ArgumentException>(() => first.Receive(AlterPrepare(original, stamped), driver.WorkerNow())).Message);
            // The refused stamped Prepare left no preparation, so the canonical one is accepted.
            coordinator.Prepare(firstEndpoint.Sequence, firstEndpoint, ScheduleTransition.Configure);
            Assert.Equal(ScheduleControlKind.Prepare, Assert.Single(received));
            Assert.Equal(initial.Projection, firstEndpoint.Projection);
            coordinator.Abort(firstEndpoint.Sequence);
            Assert.Equal([ScheduleControlKind.Prepare, ScheduleControlKind.Abort], received);
            Assert.False(coordinator.Pending);
            var replay = firstEndpoint with
            {
                Sequence = new(firstEndpoint.Sequence.Value + 1),
                Projection = new(firstEndpoint.Projection.Value + 1)
            };
            Assert.Equal("Invalid initial schedule proposal.", Assert.Throws<ArgumentException>(
                () => first.Receive(AlterPrepare(original, replay), driver.NativeNow())).Message);
        }

        void Reject(byte[] bytes, string? reason = null)
        {
            var count = accepted.Count;
            var refusal = Assert.Throws<ArgumentException>(() => Process(driver, bytes));
            if (reason is not null) Assert.Equal(reason, refusal.Message);
            Assert.Equal(count, accepted.Count);
        }

        void VerifyCanonicalReset(byte[] bytes)
        {
            var actual = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(endpointOffset));
            var read = actual.Read;
            var present = read.Presentation;
            var scene = actual.Scene!;
            var track = scene.Presentation.First(row => row.Owner == battery.Id);
            var replacementTrack = track with { Target = new(scene.Presentation.Max(row => row.Target.Value) + 1) };
            var changedTracks = scene.Presentation.Select(row => row.Target == track.Target ? replacementTrack : row);
            var changed = CopyScene(scene, scene.Identity, scene.Settings, changedTracks);
            var foreign = CopyScene(scene, new(scene.Identity.Value + 1), scene.Settings, scene.Presentation);
            foreach (var alternative in new[] { changed, foreign })
            {
                core.Presentation.ValidateAuthoredRead(read, alternative, read.Epoch);
                Reject(AlterPrepare(bytes, actual with { Scene = alternative }), "Animation Prepare changes the installed compiled scene.");
            }
            VerifyUnchangedCadence(bytes, actual);
            Reject(AlterPrepare(bytes, actual with { Result = new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase) }),
                "Prepared endpoint identity mismatch.");

            var actuator = Assert.Single(present.Actuators.ToArray());
            var motor = actuator.Motor!.Value;
            Assert.Equal(PrismaticDrivePhase.Unpowered, motor.Phase);
            Assert.Equal(0f, motor.Work);
            Assert.Equal(0f, motor.TickWork);
            foreach (var altered in new[] { motor with { Phase = PrismaticDrivePhase.Positive },
                motor with { Work = 1f }, motor with { TickWork = 1f } })
            {
                var changedRead = new PhysicsPresentationRead([actuator with { Motor = altered }], present.Loads, present.Logic,
                    present.Ropes, present.Guides, present.Surfaces, present.Transmissions, present.Retentions);
                Reject(AlterPrepare(bytes, actual with { Read = read with { Presentation = changedRead } }));
            }
        }

        void VerifyUnchangedCadence(byte[] bytes, WorkshopResponse endpoint)
        {
            var scene = endpoint.Scene!;
            Reject(AlterPrepare(bytes, endpoint with { Read = endpoint.Read with { Revision = authoredPredecessor } }),
                "Animation Prepare authority contradicts its committed command and observed progress.");
            var cadence = scene.Settings with { Animation = AnimationCadence.Hz90 };
            var settingsChanged = CopyScene(scene, scene.Identity, cadence, scene.Presentation);
            core.Presentation.ValidateAuthoredRead(endpoint.Read, settingsChanged, endpoint.Read.Epoch);
            Reject(AlterPrepare(bytes, endpoint with { Scene = settingsChanged }),
                "Schedule proposal changes settings without changing cadence.");
        }

        static ICompiledScene CopyScene(ICompiledScene scene, CompiledSceneId id, WorkshopCadenceSettings settings,
            IEnumerable<CompiledPresentationTrack> tracks) =>
            new WorkshopCompiledScene(id, scene.Revision, settings, scene.Physics, scene.Activation, tracks, scene.Owners,
                scene.RunControls, scene.MechanicalLinks);

        static byte[] AlterPrepare(byte[] original, WorkshopResponse endpoint,
            ScheduleTransition? transition = null, WorkshopSchedule? predecessor = null)
        {
            var originalHeader = WorkshopScheduleWire.ReadHeader(original);
            var payload = WorkshopWireFlatBuffers.EncodeResponse(endpoint);
            var altered = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareBytes(payload.Length)];
            original.AsSpan(0, endpointOffset).CopyTo(altered);
            WorkshopScheduleWire.WriteHeader(originalHeader with { Projection = endpoint.Projection, Revision = endpoint.Cadence },
                altered.AsSpan(0, WorkshopScheduleWire.HeaderBytes), altered.Length - WorkshopScheduleWire.HeaderBytes);
            WorkshopCadenceWire.Write(endpoint.Scene!.Settings, altered.AsSpan(64, 32));
            if (transition is { } kind) BinaryPrimitives.WriteUInt32LittleEndian(altered.AsSpan(112), (uint)kind);
            if (predecessor is { } route)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(altered.AsSpan(96), route.Revision.Value);
                BinaryPrimitives.WriteUInt64LittleEndian(altered.AsSpan(104), route.World.Epoch.Value);
            }
            BinaryPrimitives.WriteUInt64LittleEndian(altered.AsSpan(120), endpoint.Read.Epoch.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(altered.AsSpan(128), endpoint.Read.Tick.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(altered.AsSpan(136), endpoint.Publication.Value);
            payload.CopyTo(altered, endpointOffset);
            return altered;
        }
    }

    internal sealed class AnimationHost : IDisposable
    {
        private readonly AssemblyLoadContext _context = new(null, isCollectible: true);
        private readonly Lock _gate = new();
        private readonly Func<byte[], MonotonicNanoseconds, CommittedReadAdmission> _read;
        private readonly Action<byte[], MonotonicNanoseconds> _receive;
        private readonly Func<MonotonicNanoseconds, byte[]?> _probe;
        private readonly Func<byte[], MonotonicNanoseconds, bool> _reply;
        private readonly Func<byte[], MonotonicNanoseconds, byte[]?> _control;
        private readonly Action<MonotonicNanoseconds, Action<byte[]>> _evaluate;
        private readonly Func<string> _eventEpoch;
        private WorkshopClockPeer? _peer;
        private MonotonicNanoseconds _nextProbe;
        public Action<byte[]> Bootstrap { get; }
        public bool Qualified { get; private set; }
        public SimulationEpoch EventEpoch
        {
            get { lock (_gate) return new(ulong.Parse(_eventEpoch(), System.Globalization.CultureInfo.InvariantCulture)); }
        }

        public AnimationHost()
        {
            var output = new DirectoryInfo(AppContext.BaseDirectory);
            var assembly = _context.LoadFromAssemblyPath(Path.Combine(twodog.Engine.ResolveProjectDir(),
                "CuriousContraptions.Animation.Worker", "bin", output.Parent!.Name, output.Name, "browser-wasm",
                "CuriousContraptions.Animation.Worker.dll"));
            var program = assembly.GetType("CuriousContraptions.Animation.Worker.Program", throwOnError: true)!;
            var start = Bind<Action<byte[], Action<byte[]>>>("Start");
            // What the worker observes about itself goes nowhere here; a page would write it to its trace.
            Bootstrap = bytes => start(bytes, static _ => { });
            _read = Bind<Func<byte[], MonotonicNanoseconds, CommittedReadAdmission>>("ReceiveCommittedRead");
            _receive = Bind<Action<byte[], MonotonicNanoseconds>>("ReceiveScheduleControl");
            _probe = Bind<Func<MonotonicNanoseconds, byte[]?>>("CreateClockProbe");
            _reply = Bind<Func<byte[], MonotonicNanoseconds, bool>>("ReceiveClockReply");
            _control = Bind<Func<byte[], MonotonicNanoseconds, byte[]?>>("ReceiveAnimationControl");
            _evaluate = Bind<Action<MonotonicNanoseconds, Action<byte[]>>>("Evaluate");
            _eventEpoch = Bind<Func<string>>("EventEpoch");

            T Bind<T>(string name) where T : Delegate =>
                program.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.CreateDelegate<T>();
        }

        public void Start(WorkshopClockPeer peer)
        {
            Bootstrap(RuntimeTestServices.Core.Codecs.Clocks.EncodePeer(peer));
            _peer = peer;
            AdvanceClock(default);
        }

        // The external service timer runs even when Workshop has no physical or control traffic.
        public void AdvanceClock(MonotonicNanoseconds now)
        {
            var core = RuntimeTestServices.Core;
            lock (_gate)
            {
                while (_nextProbe.Value <= now.Value)
                {
                    var sent = _nextProbe;
                    var probe = _probe(sent);
                    if (!ClockUnanswered)
                    {
                        if (probe is null) throw new InvalidOperationException("The native Animation clock probe is not due.");
                        var master = new MonotonicNanoseconds(sent.Value - _masterBack);
                        Qualified = _reply(core.Codecs.Clocks.EncodeReply(probe, _peer!, master, master, _derivation, 0), sent);
                    }
                    _nextProbe = new(checked(sent.Value + (Qualified && !ClockUnanswered ? core.Clocks.RefreshSpacing : core.Clocks.StartupSpacing)));
                }
            }
        }

        private long _masterBack;
        private ClockDerivationEpoch _derivation = new(1);
        /// <summary>A worker so slow that no answer of the master clock reaches it before the question has expired.</summary>
        public bool ClockUnanswered { get; set; }

        /// <summary>From now on the master clock answers with a new derivation that is this much earlier.</summary>
        public void SetMasterBack(long nanoseconds) =>
            (_masterBack, _derivation) = (_masterBack + nanoseconds, new(_derivation.Value + 1));

        /// <summary>One look of the worker for its next pulse, and what it sends.</summary>
        public IReadOnlyList<byte[]> Evaluate(MonotonicNanoseconds now)
        {
            var sent = new List<byte[]>();
            lock (_gate) _evaluate(now, bytes => sent.Add(bytes.ToArray()));
            return sent;
        }

        /// <summary>Offers one committed read, as the worker's Service turn does from the latest-read slot.</summary>
        public CommittedReadAdmission CommittedRead(byte[] bytes, MonotonicNanoseconds received)
        {
            lock (_gate) return _read(bytes, received);
        }

        /// <summary>Delivers one one-way schedule control. The Animation worker returns nothing to its sender.</summary>
        public void Receive(byte[] bytes, MonotonicNanoseconds received)
        {
            lock (_gate) _receive(bytes, received);
        }

        /// <summary>Delivers one main-thread animation control and returns the worker's own reply; none while the control is deferred.</summary>
        public byte[]? Control(byte[] bytes, MonotonicNanoseconds received)
        {
            lock (_gate) return _control(bytes, received)?.ToArray();
        }

        public void Dispose() => _context.Unload();
    }

    [Fact]
    public void HostJournalRetainsTypedFaultsWithoutASessionPublisher()
    {
        var journal = RuntimeTestServices.Core.CreateDiagnostics();
        journal.Fault(FaultSite.WorkerEnvelope,
            new WorkerEnvelopeRejectedException(WorkerEnvelopeRejection.UnknownEnvelope, ["unexpected"]));
        var first = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(journal.Snapshot()));
        Assert.Equal(WorkshopFaultKind.Fault, first.Kind);
        Assert.Equal(FaultSite.WorkerEnvelope, first.Site);
        Assert.Contains("Unsupported worker envelope: unexpected", first.Detail, StringComparison.Ordinal);
        Assert.Null(journal.Incomplete);
        journal.Fault(FaultSite.WorkerEnvelope,
            new WorkerEnvelopeRejectedException(WorkerEnvelopeRejection.UnknownEnvelope, ["another"]));
        Assert.Equal(2, journal.Snapshot().Length);
        Assert.Equal(first, journal.Snapshot()[0]);
        Assert.Null(journal.Incomplete);
    }
}
