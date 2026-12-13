using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>Host transaction controls only. The controllable device is not a physical reference or GPU proof.</summary>
public sealed class WorkshopSimulationTests
{
    private static readonly WorkshopCadenceSettings Settings = WorkshopCadenceSettings.Default();
    private static SimulationRun Create(ControlledClock? clock = null, ControlledInstallation? installation = null, bool holdStartup = false) =>
        new(clock ?? new ControlledClock(), installation ?? new ControlledInstallation(), holdStartup);
    // The run owns the simulation, which owns (and disposes) its device; the run keeps the device for assertions.
    private sealed class SimulationRun : IAsyncDisposable
    {
        public SimulationRun(ControlledClock clock, ControlledInstallation installation, bool holdStartup)
        {
            Device = new ControlledDevice { HoldStartup = holdStartup };
            Simulation = new WorkshopSimulation(Device, clock, CompiledSceneFixture.Compile(new(new(1), Settings, WorkshopInstances.Empty)), new(1), installation, GpuDeviceOwnership.Owned);
        }
        public WorkshopSimulation Simulation { get; }
        public ControlledDevice Device { get; }
        public ValueTask DisposeAsync() => Simulation.DisposeAsync();
    }
    private static WorkshopConstruction BallConstruction(ulong revision = 2) =>
        new(new(revision), Settings, new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(0xfffffffe), 0, 4, 0, 0, 0, 0, 1)));

    [Fact]
    public async Task RoundedGpuRotationCommitsThroughTheSimulationReadBoundary()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var admission = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        device.CompleteAdmission(0); await admission;
        await simulation.Run();
        var advance = simulation.Advance().AsTask();
        // Computed normalized f32 output uses the same canonical unit-rotation contract as authoring.
        var rotation = CanonicalRotation.Normalize(0, 0, -.30151367f, MathF.Sqrt(1 - .30151367f * .30151367f));
        device.CompleteAdvance(0, read => ChangeOnlyBody(read, body => body with { Rotation = rotation }));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await advance).Outcome);
        Assert.Equal(WorkshopSimulationPhase.Running, simulation.Phase);
        Assert.Equal(rotation, simulation.Committed.Bodies[0].Rotation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public async Task CompletePopulationSharesTimeAndResetRestoresEveryBody(int count)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = PopulationConstruction(count);
        var admission = simulation.Construct(CompiledSceneFixture.Compile(construction)).AsTask();
        device.CompleteAdmission(0); await admission;
        var initial = simulation.Committed;
        Assert.Equal(count, initial.Bodies.Count);
        await simulation.Run();
        var advance = simulation.Advance().AsTask(); device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await advance).Outcome);
        Assert.Equal(1ul, simulation.Committed.Tick.Value);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(initial.Bodies[i].Body.Id, simulation.Committed.Bodies[i].Body.Id);
            Assert.Equal(simulation.Committed.Epoch.Value, simulation.Committed.Bodies[i].Body.Epoch);
            Assert.Equal(1ul, simulation.Committed.Bodies[i].Body.Tick);
        }
        var reset = simulation.Reset().AsTask(); device.CompleteAdmission(1); await reset;
        Assert.Equal(0ul, simulation.Committed.Tick.Value);
        Assert.Equal(count, simulation.Committed.Bodies.Count);
        for (var i = 0; i < count; i++)
        {
            var expected = initial.Bodies[i] with
            { Body = initial.Bodies[i].Body with { Epoch = simulation.Committed.Epoch.Value } };
            Assert.Equal(expected, simulation.Committed.Bodies[i]);
        }
        Assert.Equal(construction.Revision, simulation.Scene.Revision);
        Assert.Equal(construction.Instances.Select(instance => instance.Id), simulation.Scene.Owners);
    }

    public enum PopulationChange { MissingLast, ForeignLast }

    [Theory]
    [InlineData(PopulationChange.MissingLast)]
    [InlineData(PopulationChange.ForeignLast)]
    public async Task InvalidNonfirstMemberCannotReplaceCompleteCommittedPopulation(PopulationChange change)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var admission = simulation.Construct(CompiledSceneFixture.Compile(PopulationConstruction(16))).AsTask();
        device.CompleteAdmission(0); await admission;
        await simulation.Run();
        var before = simulation.Committed;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0, read =>
        {
            var values = Enumerable.Range(0, read.Bodies.Count).Select(i => read.Bodies[i]).ToArray();
            if (change == PopulationChange.MissingLast) Array.Resize(ref values, 15);
            else values[15] = values[15] with { Body = values[15].Body with { Id = new(999) } };
            return read with { Bodies = new(values) };
        });
        Assert.Equal(WorkshopCommandOutcome.Faulted, (await advance).Outcome);
        Assert.Equal(before, simulation.Committed);
        Assert.Equal(16, simulation.Committed.Bodies.Count);
    }

    private static WorkshopConstruction PopulationConstruction(int count) =>
        new(new(2), Settings, new(Enumerable.Range(0, count).Select(i =>
            (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new((ulong)i + 1),
                (float)((i % 4) * 2), 4, (float)((i / 4) * 2), 0, 0, 0, 1)).ToArray()));

    public enum InitialSurfaceObservation { ExactZero, ForeignFrame, PositiveDeflection }

    [Theory]
    [InlineData(InitialSurfaceObservation.ExactZero)]
    [InlineData(InitialSurfaceObservation.ForeignFrame)]
    [InlineData(InitialSurfaceObservation.PositiveDeflection)]
    public async Task AConstructCandidateMustAdmitItsExactUnloadedSurface(InitialSurfaceObservation observation)
    {
        await using var harness = Create();
        var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        GpuBodyId priorBed = new(3), bed = new(1), wall = new(2);
        var incumbent = CompiledSceneFixture.Compile(SurfaceConstruction(new(2), priorBed, wall));
        var establish = simulation.Construct(incumbent).AsTask();
        device.CompleteAdmission(0, read => read with { Presentation = new([], [], surfaces: [new(priorBed, 0f)]) });
        Assert.Equal(WorkshopCommandOutcome.Applied, (await establish).Outcome);
        var before = simulation.Committed;
        Assert.Equal(new CompliantSurfaceRead(priorBed, 0f), Assert.Single(before.Presentation.Surfaces.ToArray()));

        var candidate = CompiledSceneFixture.Compile(SurfaceConstruction(new(3), bed, wall));
        var declared = Assert.Single(candidate.Physics.CompliantSurfaces.ToArray());
        var offered = observation switch
        {
            InitialSurfaceObservation.ExactZero => new CompliantSurfaceRead(bed, 0f),
            InitialSurfaceObservation.ForeignFrame => new CompliantSurfaceRead(wall, 0f),
            InitialSurfaceObservation.PositiveDeflection => new CompliantSurfaceRead(bed, declared.ArrivalDepth),
            _ => throw new ArgumentOutOfRangeException(nameof(observation))
        };
        var pending = simulation.Construct(candidate).AsTask();
        device.CompleteAdmission(1, read => read with { Presentation = new([], [], surfaces: [offered]) });
        var result = await pending;
        if (observation == InitialSurfaceObservation.ExactZero)
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), result);
            Assert.Same(candidate, simulation.Scene);
            Assert.True(simulation.Committed.Epoch.Value > before.Epoch.Value);
            Assert.True(simulation.Committed.PhysicalRevision.IsAdmission);
            Assert.Equal(new CompliantSurfaceRead(bed, 0f), Assert.Single(simulation.Committed.Presentation.Surfaces.ToArray()));
        }
        else
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), result);
            Assert.Same(incumbent, simulation.Scene);
            AssertSameCommittedSurfaceRead(before, simulation.Committed);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAdvancedReadWithAForeignSurfaceFrameCannotCommit(bool replaceFrame)
    {
        await using var harness = Create();
        var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        GpuBodyId bed = new(1), wall = new(2);
        var compiled = CompiledSceneFixture.Compile(SurfaceConstruction(new(2), bed, wall));
        var admission = simulation.Construct(compiled).AsTask();
        device.CompleteAdmission(0, read => read with { Presentation = new([], [], surfaces: [new(bed, 0f)]) });
        Assert.Equal(WorkshopCommandOutcome.Applied, (await admission).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var before = simulation.Committed;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0, read => replaceFrame
            ? read with { Presentation = new([], [], surfaces: [new(wall, 0f)]) }
            : read);
        var result = await advance;
        if (replaceFrame)
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), result);
            AssertSameCommittedSurfaceRead(before, simulation.Committed);
            Assert.Same(compiled, simulation.Scene);
        }
        else
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), result);
            Assert.True(simulation.Committed.Tick.Value > before.Tick.Value);
            Assert.Equal(new CompliantSurfaceRead(bed, 0f), Assert.Single(simulation.Committed.Presentation.Surfaces.ToArray()));
        }
    }

    private static WorkshopConstruction SurfaceConstruction(ConstructionRevision revision, GpuBodyId bed, GpuBodyId wall) =>
        new(revision, Settings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("trampoline"), bed, 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), wall, 5, 3, 0, 0, 0, 0, 1)));

    private static void AssertSameCommittedSurfaceRead(WorkshopRead before, WorkshopRead after)
    {
        Assert.Equal((before.Epoch, before.Tick, before.PhysicalRevision, before.Revision, before.Capture),
            (after.Epoch, after.Tick, after.PhysicalRevision, after.Revision, after.Capture));
        Assert.Equal(before.Presentation.Surfaces.ToArray(), after.Presentation.Surfaces.ToArray());
    }

    [Fact]
    public async Task SaveChangesRevisionOnceWithoutChangingWorldOrDispatchingGpu()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var construction = simulation.Scene;
        var commits = device.Commits;
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.Save().Outcome);
        Assert.Equal(before with { Revision = new(before.Revision.Value + 1) }, simulation.Committed);
        Assert.Equal(construction.Revision, simulation.Scene.Revision);
        Assert.Equal(construction.Owners, simulation.Scene.Owners);
        Assert.Equal(commits, device.Commits);
        Assert.Empty(device.Admissions);
        await simulation.Run();
        var running = simulation.Committed;
        Assert.Equal(WorkshopRejection.WrongPhase, simulation.Save().Reason);
        Assert.Equal(running, simulation.Committed);
    }

    [Fact]
    public async Task SaveCannotOvertakePendingConstruction()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var admission = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        Assert.Equal(WorkshopCommandOutcome.Rejected, simulation.Save().Outcome);
        Assert.Equal(before, simulation.Committed);
        device.CompleteAdmission(0);
        await admission;
    }

    [Fact]
    public async Task RunRemainsPendingUntilRecipientsPrepareWithoutRestampingOrGpuWork()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var commits = device.Commits;
        installation.HoldNext = true;
        var run = simulation.Run().AsTask();
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.False(run.IsCompleted);
        Assert.Equal(WorkshopRejection.Busy, (await simulation.Run()).Reason);
        Assert.Equal(before, simulation.Committed);
        Assert.Empty(device.Admissions);
        installation.Complete(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await run).Outcome);
        Assert.Equal(WorkshopSimulationPhase.Running, simulation.Phase);
        Assert.Equal(before.Capture, simulation.Committed.Capture);
        Assert.Equal(before.Tick, simulation.Committed.Tick);
        Assert.Equal(commits, device.Commits);
    }

    [Fact]
    public async Task RejectedGpuAdmissionPreservesExactConstructionAndRead()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = simulation.Scene;
        var read = simulation.Committed;
        var admission = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        device.Admissions[0].Completion.SetException(new GpuAdmissionException("Overlap."));
        Assert.Equal(WorkshopRejection.GpuAdmission, (await admission).Reason);
        Assert.Equal(construction.Revision, simulation.Scene.Revision);
        Assert.Equal(construction.Owners, simulation.Scene.Owners);
        Assert.Equal(read, simulation.Committed);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
    }

    [Fact]
    public async Task ResetSupersedesPendingRunWithoutLateOverwrite()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = BallConstruction();
        var admission = simulation.Construct(CompiledSceneFixture.Compile(construction)).AsTask();
        device.CompleteAdmission(0); await admission;
        installation.HoldNext = true;
        var firstRun = simulation.Run().AsTask();
        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await reset).Outcome);
        var restored = simulation.Committed;
        installation.Complete(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await firstRun).Outcome);
        Assert.Equal(restored, simulation.Committed);
        Assert.Equal(construction.Revision, simulation.Scene.Revision);
        Assert.Equal(construction.Instances.Select(instance => instance.Id), simulation.Scene.Owners);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
    }

    [Fact]
    public async Task OldAdvanceCannotClearNewEpochsInFlightOwner()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var run = simulation.Run().AsTask();
        await run;
        var oldAdvance = simulation.Advance().AsTask();
        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(0);
        await reset;
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await oldAdvance).Outcome);
        run = simulation.Run().AsTask();
        await run;
        var newAdvance = simulation.Advance().AsTask();
        Assert.Equal(WorkshopRejection.Busy, (await simulation.Advance()).Reason);
        device.CompleteAdvance(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await newAdvance).Outcome);
        Assert.Equal(1UL, simulation.Committed.Tick.Value);
    }

    // A scheduling fault stop (the former device-loss path's only surviving use, Story 9.4b) supersedes the in-flight
    // tick and keeps the last committed read.
    [Theory]
    [InlineData(WorkshopRejection.Capacity)] [InlineData(WorkshopRejection.ReliableStalled)] [InlineData(WorkshopRejection.Transport)]
    public async Task AFaultStopInvalidatesPendingCommitAndRetainsLastRead(WorkshopRejection reason)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var run = simulation.Run().AsTask();
        await run;
        var committed = simulation.Committed;
        var advance = simulation.Advance().AsTask();
        simulation.StopSimulation(reason);
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await advance).Outcome);
        Assert.Equal(WorkshopSimulationPhase.Faulted, simulation.Phase);
        Assert.Equal(reason, simulation.Fault);
        Assert.Equal(committed, simulation.Committed);
    }

    [Fact]
    public async Task ForeignGpuBodyCannotReplaceConstruction()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Scene;
        var pending = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        var request = device.Admissions[0];
        var correct = ControlledDevice.Initial(request.Construction, request.Epoch);
        request.Completion.SetResult(new(request.Sequence, ChangeOnlyBody(correct, value => value with { Body = value.Body with { Id = new(7) } })));
        Assert.Equal(WorkshopCommandOutcome.Faulted, (await pending).Outcome);
        Assert.Equal(before, simulation.Scene);
    }

    [Fact]
    public async Task DisposeInvalidatesPendingInstallationAndOwnsDeviceOnce()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        installation.HoldNext = true;
        var pending = simulation.Run().AsTask();
        await simulation.DisposeAsync();
        installation.Complete(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await pending).Outcome);
        await simulation.DisposeAsync();
        Assert.Equal(1, device.Disposals);
        Assert.Equal(1, installation.Retirements);
        Assert.Equal(WorkshopSimulationPhase.Disposed, simulation.Phase);
    }

    [Fact]
    public async Task StartupRejectsRunUntilGpuReadyAndRunPreservesGeneration()
    {
        await using var harness = Create(holdStartup: true); var (simulation, device) = (harness.Simulation, harness.Device);
        var startup = simulation.Initialize().AsTask();
        Assert.Equal(WorkshopSimulationPhase.Initializing, simulation.Phase);
        Assert.Equal(WorkshopRejection.WrongPhase, (await simulation.Run()).Reason);
        device.CompleteAdmission(0);
        await startup;
        var generation = simulation.Epoch;
        var run = simulation.Run().AsTask();
        await run;
        Assert.Equal(generation, simulation.Epoch);
    }

    [Fact]
    public async Task HeldResetRejectsRepeatedRequestsAndRestoresBitsAfterChangedPose()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = BallConstruction();
        var admission = simulation.Construct(CompiledSceneFixture.Compile(construction)).AsTask();
        device.CompleteAdmission(0); await admission;
        var run = simulation.Run().AsTask();
        await run;
        var initialGeneration = simulation.Epoch;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0, read => ChangeOnlyBody(read, value => value with { Body = value.Body with
            { Cell = new(0, 48, 0), Local = new(0f, 0.25f, 0f), Velocity = new(0f, -3.2f, 0f) } }));
        await advance;
        Assert.NotEqual(construction.Instances.ToArray().Single(instance => instance.PartId == new PartId("ball")).Cell, simulation.Committed.Bodies[0].Body.Cell);
        var reset = simulation.Reset().AsTask();
        for (var i = 0; i < 8; i++) Assert.Equal(WorkshopRejection.Busy, (await simulation.Reset()).Reason);
        Assert.Equal(2, device.Admissions.Count);
        device.CompleteAdmission(1); await reset;
        Assert.Equal(initialGeneration.Value + 1, simulation.Epoch.Value);
        Assert.Equal(ControlledDevice.Initial(CompiledSceneFixture.Compile(construction), simulation.Epoch).Bodies[0].Body,
            simulation.Committed.Bodies[0].Body);
        Assert.Equal(construction.Revision, simulation.Scene.Revision);
        Assert.Equal(construction.Instances.Select(instance => instance.Id), simulation.Scene.Owners);
    }

    [Fact]
    public async Task ChangedSignedZeroInAdmissionCannotCommit()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var command = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        var request = device.Admissions[0];
        var candidate = ControlledDevice.Initial(request.Construction, request.Epoch);
        var ball = candidate.Bodies[0].Body;
        request.Completion.SetResult(new(request.Sequence, ChangeOnlyBody(candidate, value => value with
            { Body = ball with { Local = ball.Local with { X = BitConverter.UInt32BitsToSingle(0x80000000) } } })));
        Assert.Equal(WorkshopCommandOutcome.Faulted, (await command).Outcome);
        Assert.Equal(before, simulation.Committed);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TwoCancelledGpuOwnersRetainTheirExactResultsUntilEachSettles(bool configureFirst, bool secondSettlesFirst)
    {
        await using var harness = Create();
        var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var incumbent = simulation.Committed;
        var scene = simulation.Scene;
        var profile = simulation.Profile;
        var before = device.Commits;
        var settings = Settings with { Simulation = SimulationCadence.Hz240 };
        var first = configureFirst
            ? simulation.Configure(CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)), new(2)).AsTask()
            : simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        var second = simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.Equal(WorkshopRejection.Busy, (await simulation.Reset()).Reason);
        Assert.Equal(2, device.Admissions.Count);

        var expected = new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled);
        var (earlier, later) = secondSettlesFirst ? (1, 0) : (0, 1);
        Settle(earlier);
        var requests = new[] { first, second };
        Assert.Equal(expected, await requests[earlier].WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.False(requests[later].IsCompleted);
        Assert.True(simulation.HasPendingGpuOperation);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.Equal(incumbent.Epoch, simulation.Epoch);
        Assert.Equal(incumbent.Tick, simulation.Committed.Tick);
        Assert.Equal(incumbent.PhysicalRevision, simulation.Committed.PhysicalRevision);
        Assert.Equal(incumbent.Revision.Value + 2, simulation.Revision.Value);
        Assert.Equal(profile, simulation.Profile);
        Assert.Same(scene, simulation.Scene);
        Assert.Equal(before, device.Commits);

        var fresh = simulation.Reset().AsTask();
        Assert.Equal(3, device.Admissions.Count);
        device.CompleteAdmission(2);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await fresh.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Outcome);
        Assert.Equal(before + 1, device.Commits);
        Assert.False(requests[later].IsCompleted);
        Assert.True(simulation.HasPendingGpuOperation);
        var installedEpoch = simulation.Epoch;
        var installedRevision = simulation.Revision;
        Settle(later);
        Assert.Equal(expected, await requests[later].WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.False(simulation.HasPendingGpuOperation);
        Assert.Equal(installedEpoch, simulation.Epoch);
        Assert.Equal(installedRevision, simulation.Revision);
        Assert.Equal(before + 1, device.Commits);
        Assert.Same(scene, simulation.Scene);

        void Settle(int index)
        {
            if (index == 0 && configureFirst)
                device.Admissions[index].Completion.SetException(new InvalidOperationException("Late Configure admission failure."));
            else device.CompleteAdmission(index);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task CancelOfSupersedingResetRestoresStableBuilding(bool resetSettlesFirst, bool installationHeld)
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation);
        var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var incumbent = simulation.Scene;
        var profile = simulation.Profile;
        var commits = device.Commits;
        var settings = Settings with { Simulation = SimulationCadence.Hz240 };
        var configure = simulation.Configure(CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)), new(2)).AsTask();
        if (installationHeld)
        {
            installation.HoldNext = true;
            device.CompleteAdmission(0);
            Assert.Single(installation.Pending);
        }
        Assert.Equal(WorkshopSimulationPhase.Admitting, simulation.Phase);
        var reset = simulation.Reset().AsTask();
        Assert.Equal(WorkshopSimulationPhase.Resetting, simulation.Phase);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), simulation.CancelPending());
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.Equal(before.Revision.Value + 1, simulation.Revision.Value);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted), simulation.CancelPending());
        Assert.Equal(before.Revision.Value + 1, simulation.Revision.Value);

        var tasks = new[] { configure, reset };
        var results = new WorkshopCommandResult[] { new(WorkshopCommandOutcome.Superseded, WorkshopRejection.None),
            new(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled) };
        var (first, second) = resetSettlesFirst ? (1, 0) : (0, 1);
        await Settle(first);
        Assert.False(tasks[second].IsCompleted);
        await Settle(second);
        Assert.False(simulation.HasPendingGpuOperation);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.Equal(before.Revision.Value + 1, simulation.Revision.Value);
        Assert.Equal(before.Epoch, simulation.Committed.Epoch);
        Assert.Equal(before.Tick, simulation.Committed.Tick);
        Assert.Equal(before.PhysicalRevision, simulation.Committed.PhysicalRevision);
        Assert.Equal(profile, simulation.Profile);
        Assert.Same(incumbent, simulation.Scene);
        Assert.Equal(commits, device.Commits);

        async Task Settle(int index)
        {
            if (index == 0 && installationHeld)
                installation.Pending[0].Completion.SetException(new WorkshopInstallationException(new IOException("Superseded Configure installation failed.")));
            else if (index == 0)
                device.Admissions[index].Completion.SetException(new InvalidOperationException("Superseded Configure GPU admission failed."));
            else device.CompleteAdmission(index);
            Assert.Equal(results[index], await tasks[index].WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeldConfigureInstallationDistinguishesCancelFromDisposal(bool cancelled)
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation);
        var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Committed;
        var commits = device.Commits;
        installation.HoldNext = true;
        var settings = Settings with { Simulation = SimulationCadence.Hz240 };
        var configure = simulation.Configure(CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)), new(2)).AsTask();
        device.CompleteAdmission(0);
        var pending = Assert.Single(installation.Pending);
        Assert.False(configure.IsCompleted);
        if (cancelled)
            Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        else
            await simulation.DisposeAsync();
        pending.Completion.SetException(new WorkshopInstallationException());
        var expected = cancelled
            ? new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled)
            : new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.Transport);
        Assert.Equal(expected, await configure.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(cancelled ? WorkshopSimulationPhase.Building : WorkshopSimulationPhase.Disposed, simulation.Phase);
        Assert.Equal(before.Revision.Value + (cancelled ? 1UL : 0UL), simulation.Revision.Value);
        Assert.Equal(before.Epoch, simulation.Epoch);
        Assert.Equal(before.PhysicalRevision, simulation.Committed.PhysicalRevision);
        Assert.Equal(commits, device.Commits);
        Assert.False(simulation.HasPendingGpuOperation);
    }

    [Fact]
    public async Task CancelBeforeCommitRetainsOldReadAndOriginalOutcome()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var old = simulation.Committed;
        var request = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        Assert.Equal(old with { Revision = new(1) }, simulation.Committed);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.False(request.IsCompleted);
        device.CompleteAdmission(0);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled), await request);
        Assert.Equal(old with { Revision = new(1) }, simulation.Committed);
        Assert.Equal(WorkshopRejection.AlreadyCommitted, simulation.CancelPending().Reason);
        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await reset).Outcome);
        Assert.Equal(0, simulation.Committed.Bodies.Count);
    }

    public enum AdvancedIdentityChange { None, Body, World, Tick }

    [Theory]
    [InlineData(AdvancedIdentityChange.None)]
    [InlineData(AdvancedIdentityChange.Body)]
    [InlineData(AdvancedIdentityChange.World)]
    [InlineData(AdvancedIdentityChange.Tick)]
    public async Task GenericAdvanceAcceptsLateralMotionButRejectsChangedIdentity(AdvancedIdentityChange change)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var admit = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask();
        device.CompleteAdmission(0); await admit;
        await simulation.Run();
        var before = simulation.Committed;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0, read =>
        {
            var body = read.Bodies[0].Body;
            body = body with { Local = new(.25f, body.Local.Y, -.25f),
                Velocity = new(1f, 0f, -1f) };
            return change switch
            {
                AdvancedIdentityChange.None => ChangeOnlyBody(read, value => value with { Body = body }),
                AdvancedIdentityChange.Body => ChangeOnlyBody(read, value => value with { Body = body with { Id = new(body.Id.Value + 1) } }),
                AdvancedIdentityChange.World => ChangeOnlyBody(read with { Epoch = new(read.Epoch.Value + 1) },
                    value => value with { Body = body with { Epoch = read.Epoch.Value + 1 } }),
                AdvancedIdentityChange.Tick => ChangeOnlyBody(read with { Tick = new(read.Tick.Value + 1) },
                    value => value with { Body = body with { Tick = read.Tick.Value + 1 } }),
                _ => throw new ArgumentOutOfRangeException(nameof(change))
            };
        });
        Assert.Equal(change == AdvancedIdentityChange.None ? WorkshopCommandOutcome.Applied : WorkshopCommandOutcome.Faulted,
            (await advance).Outcome);
        if (change != AdvancedIdentityChange.None) Assert.Equal(before, simulation.Committed);
        else
        {
            Assert.Equal(.25f, simulation.Committed.Bodies[0].Body.Local.X);
            Assert.Equal(-.25f, simulation.Committed.Bodies[0].Body.Local.Z);
            Assert.Equal(1f, simulation.Committed.Bodies[0].Body.Velocity.X);
            Assert.Equal(-1f, simulation.Committed.Bodies[0].Body.Velocity.Z);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelledResetKeepsPriorModeAndOnlyCancelAdvancesAuthority(bool completed)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        Assert.Equal(new AuthorityRevision(0), simulation.Revision);
        var run = simulation.Run().AsTask();
        await run;
        Assert.Equal(new AuthorityRevision(1), simulation.Revision);
        if (completed)
        {
            for (var i = 0; i < 3600; i++)
            {
                var tick = simulation.Advance().AsTask();
                device.CompleteAdvance(i);
                Assert.Equal(WorkshopCommandOutcome.Applied, (await tick).Outcome);
            }
            await simulation.CompleteRun();
        }
        var before = simulation.Committed;
        var phase = simulation.Phase;
        var epoch = simulation.Epoch;
        var reset = simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        Assert.Equal(phase, simulation.Phase);
        Assert.Equal(before with { Revision = new(before.Revision.Value + 1) }, simulation.Committed);
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await reset).Outcome);
        Assert.Equal(epoch, simulation.Epoch);
        Assert.Equal(before.Revision.Value + 1, simulation.Revision.Value);
        var appliedReset = simulation.Reset().AsTask();
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await appliedReset).Outcome);
        Assert.Equal(before.Revision.Value + 2, simulation.Revision.Value);
        Assert.Equal(epoch.Value + 1, simulation.Epoch.Value);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.Equal(new ConstructionRevision(1), simulation.Scene.Revision);
    }

    // Story 9R.3 D4: Reset alone restores the authored enable. The in-run control survives a Reset that never commits (cancelled),
    // and is cleared only once a Reset commits, so no control is held in the Build phase and the authored enable applies again.
    [Fact]
    public async Task ACommittedResetClearsInRunSupplyControlsAndACancelledOneKeepsThem()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var battery = PlacedParts.Battery(new(7), 0, 3, 0, enabled: ElectricalEnable.Disabled);
        var admission = simulation.Construct(CompiledSceneFixture.Compile(new(new(2), Settings, new(battery)))).AsTask();
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await admission).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var row = Assert.Single(simulation.Scene.RunControls);
        var enabled = RunControlValue.Of(ElectricalEnable.Enabled);
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(battery.Id, row.Id, enabled)).Outcome);
        Assert.Equal(enabled, simulation.HeldRunControl(row.Id));

        var cancelled = simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await cancelled).Outcome);
        Assert.Equal(enabled, simulation.HeldRunControl(row.Id));

        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(2);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await reset).Outcome);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
        Assert.Null(simulation.HeldRunControl(row.Id));
    }

    // engine-run-control-table: a control sent while another operation is pending is refused Busy and holds nothing; the pending tick
    // carries the authored enable.
    [Fact]
    public async Task AControlWhileAnOperationIsPendingIsRefusedBusy()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var battery = PlacedParts.Battery(new(7), 0, 3, 0, enabled: ElectricalEnable.Disabled);
        var admission = simulation.Construct(CompiledSceneFixture.Compile(new(new(2), Settings, new(battery)))).AsTask();
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await admission).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var row = Assert.Single(simulation.Scene.RunControls);
        var pending = simulation.Advance().AsTask();
        var refused = simulation.ConfigureRunControl(new(battery.Id, row.Id, RunControlValue.Of(ElectricalEnable.Enabled)));
        Assert.Equal((WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), (refused.Outcome, refused.Reason));
        Assert.Null(simulation.HeldRunControl(row.Id));
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await pending).Outcome);
        Assert.Equal([ElectricalEnable.Disabled], device.Controls[0].SourceEnable);
    }

    // engine-run-control-table: a tick that is discarded (its Advance superseded by a Reset that is then cancelled) keeps the held
    // control, and the next committed step still hands it to the engine.
    [Fact]
    public async Task ADiscardedTickKeepsTheHeldControlForTheNextCommittedStep()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var battery = PlacedParts.Battery(new(7), 0, 3, 0, enabled: ElectricalEnable.Disabled);
        var admission = simulation.Construct(CompiledSceneFixture.Compile(new(new(2), Settings, new(battery)))).AsTask();
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await admission).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var row = Assert.Single(simulation.Scene.RunControls);
        var enabled = RunControlValue.Of(ElectricalEnable.Enabled);
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(battery.Id, row.Id, enabled)).Outcome);

        var discarded = simulation.Advance().AsTask();
        var reset = simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await reset).Outcome);
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await discarded).Outcome);
        Assert.Equal(new SimulationTick(0), simulation.Committed.Tick);
        Assert.Equal(enabled, simulation.HeldRunControl(row.Id));

        var next = simulation.Advance().AsTask();
        device.CompleteAdvance(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await next).Outcome);
        Assert.Equal(new SimulationTick(1), simulation.Committed.Tick);
        Assert.Equal([ElectricalEnable.Enabled], device.Controls[1].SourceEnable);
    }

    // engine-revolute-drive-target: a lone Motor (unsupplied) compiles one RevoluteDriveTarget row; its authored speed is 6 rad/s.
    private static readonly GpuBodyId DrivenOwner = new(7);
    private static WorkshopConstruction DriveConstruction() => new(new(2), Settings, new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), DrivenOwner,
        0, 4, 0, 0, 0, 0, 1, new([new(new("speed"), 6f), new(new("torque"), 20f)]))));
    private static float Target(IPhysicsSceneDeclaration physics, WorkshopRead read)
    {
        for (var i = 0; i < read.DriveTargets.Count; i++)
            if (read.DriveTargets[i].Owner == DrivenOwner)
                return read.RunControl(physics, DrivenOwner, RunControlLane.RevoluteDriveTarget, joint: read.DriveTargets[i].Joint).Scalar;
        throw new InvalidOperationException();
    }

    private static async Task<RunControlRow> RunDriven(WorkshopSimulation simulation, ControlledDevice device)
    {
        await simulation.Initialize();
        var admission = simulation.Construct(CompiledSceneFixture.Compile(DriveConstruction())).AsTask();
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await admission).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        return Assert.Single(simulation.Scene.RunControls);
    }

    // The committed target is validated on every advanced read: a candidate that does not commit the held speed (here it keeps the
    // previous target) faults the advance with InvalidRead. Control: the same candidate committing the held value is applied and reads it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACandidateThatDropsAHeldSpeedControlFaultsTheAdvance(bool dropped)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        var row = await RunDriven(simulation, device);
        Assert.Equal(6f, Target(simulation.Scene.Physics, simulation.Committed));
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(DrivenOwner, row.Id, RunControlValue.Of(12f))).Outcome);
        var source = simulation.Committed;

        var advance = simulation.Advance().AsTask();
        Assert.Equal([12f], device.Controls[0].DriveTarget);
        device.CompleteAdvance(0, dropped ? read => read with { DriveTargets = source.DriveTargets } : (Func<WorkshopRead, WorkshopRead>?)null);
        var result = await advance;

        if (dropped)
        {
            Assert.Equal((WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), (result.Outcome, result.Reason));
            Assert.Equal(WorkshopSimulationPhase.Faulted, simulation.Phase);
        }
        else
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, result.Outcome);
            Assert.Equal(12f, Target(simulation.Scene.Physics, simulation.Committed));
        }
    }

    // Without a held control the committed target must stay the previous one: a candidate that changes it unasked faults the advance.
    [Fact]
    public async Task ACandidateThatChangesTheTargetWithoutAHeldControlFaultsTheAdvance()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        _ = await RunDriven(simulation, device);
        var source = simulation.Committed;
        var advance = simulation.Advance().AsTask();
        Assert.Equal([6f], device.Controls[0].DriveTarget);
        device.CompleteAdvance(0, read => read with { DriveTargets = new([source.DriveTargets[0] with { TargetSpeed = 12f }]) });
        var result = await advance;
        Assert.Equal((WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), (result.Outcome, result.Reason));
    }

    // A held speed survives a discarded tick and a cancelled Reset: the next committed step still hands it to the engine. A committed
    // Reset then clears it, and the following run hands the engine the authored target again.
    [Fact]
    public async Task AHeldSpeedSurvivesADiscardedTickAndACancelledResetAndACommittedResetClearsIt()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        var row = await RunDriven(simulation, device);
        var faster = RunControlValue.Of(12f);
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(DrivenOwner, row.Id, faster)).Outcome);

        var discarded = simulation.Advance().AsTask();
        var cancelled = simulation.Reset().AsTask();
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.CancelPending().Outcome);
        device.CompleteAdmission(1);
        Assert.Equal(WorkshopCommandOutcome.Cancelled, (await cancelled).Outcome);
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await discarded).Outcome);
        Assert.Equal((new SimulationTick(0), 6f), (simulation.Committed.Tick, Target(simulation.Scene.Physics, simulation.Committed)));
        Assert.Equal(faster, simulation.HeldRunControl(row.Id));

        var next = simulation.Advance().AsTask();
        device.CompleteAdvance(1);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await next).Outcome);
        Assert.Equal([12f], device.Controls[1].DriveTarget);
        Assert.Equal(12f, Target(simulation.Scene.Physics, simulation.Committed));

        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(2);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await reset).Outcome);
        Assert.Null(simulation.HeldRunControl(row.Id));
        Assert.Equal(6f, Target(simulation.Scene.Physics, simulation.Committed));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var after = simulation.Advance().AsTask();
        device.CompleteAdvance(2);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await after).Outcome);
        Assert.Equal([6f], device.Controls[2].DriveTarget);
    }

    public enum DriveReadDefect { Target, Owner, Missing, Extra }

    /// <summary>The drive-target read <paramref name="read"/> with one defect: another target, a foreign owner, no row, or a second row.</summary>
    private static PhysicsDriveTargetRead Defective(WorkshopRead read, DriveReadDefect defect) => defect switch
    {
        DriveReadDefect.Target => new([read.DriveTargets[0] with { TargetSpeed = 7f }]),
        DriveReadDefect.Owner => new([read.DriveTargets[0] with { Owner = new(999) }]),
        DriveReadDefect.Missing => default,
        DriveReadDefect.Extra => new([read.DriveTargets[0], read.DriveTargets[0]]),
        _ => throw new ArgumentOutOfRangeException(nameof(defect))
    };

    // Admission must commit exactly the compiled drive table's declared targets under their owners: an admission read with another
    // target, a foreign owner, no drive row or an extra one is refused (Faulted, InvalidRead), nothing is committed and the scene is not
    // installed. Control: the same admission served unchanged is applied (RunDriven).
    [Theory]
    [InlineData(DriveReadDefect.Target)]
    [InlineData(DriveReadDefect.Owner)]
    [InlineData(DriveReadDefect.Missing)]
    [InlineData(DriveReadDefect.Extra)]
    public async Task AnAdmissionReadWithoutTheDeclaredDriveTargetsIsRefused(DriveReadDefect defect)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var commits = device.Commits;
        var scene = simulation.Scene.Identity;
        var admission = simulation.Construct(CompiledSceneFixture.Compile(DriveConstruction())).AsTask();
        device.CompleteAdmission(0, read => read with { DriveTargets = Defective(read, defect) });
        var result = await admission;
        Assert.Equal((WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), (result.Outcome, result.Reason));
        Assert.Equal((commits, scene), (device.Commits, simulation.Scene.Identity));
    }

    // Every advanced read keeps each drive row's owner and the drive population: a candidate whose drive row names a foreign owner,
    // or that drops or adds a row, faults the advance even when its target is the authorised one, and nothing is committed.
    [Theory]
    [InlineData(DriveReadDefect.Owner)]
    [InlineData(DriveReadDefect.Missing)]
    [InlineData(DriveReadDefect.Extra)]
    public async Task AnAdvancedReadWithAForeignOrMissingDriveRowFaultsTheAdvance(DriveReadDefect defect)
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        _ = await RunDriven(simulation, device);
        var commits = device.Commits;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0, read => read with { DriveTargets = Defective(read, defect) });
        var result = await advance;
        Assert.Equal((WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), (result.Outcome, result.Reason));
        Assert.Equal((commits, new SimulationTick(0)), (device.Commits, simulation.Committed.Tick));
    }

    // While Paused a second speed control replaces the first; the next Step hands the engine the second and commits it.
    [Fact]
    public async Task APausedSpeedControlIsReplacedByASecondAndAppliedByTheNextStep()
    {
        await using var harness = Create(); var (simulation, device) = (harness.Simulation, harness.Device);
        var row = await RunDriven(simulation, device);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Pause()).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(DrivenOwner, row.Id, RunControlValue.Of(10f))).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, simulation.ConfigureRunControl(new(DrivenOwner, row.Id, RunControlValue.Of(14f))).Outcome);
        Assert.Equal(RunControlValue.Of(14f), simulation.HeldRunControl(row.Id));
        Assert.Equal(6f, Target(simulation.Scene.Physics, simulation.Committed));

        var step = simulation.StepOnce().AsTask();
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await step).Outcome);
        Assert.Equal([14f], device.Controls[0].DriveTarget);
        Assert.Equal(14f, Target(simulation.Scene.Physics, simulation.Committed));
    }

    [Theory]
    [InlineData(0UL, 1UL)]
    [InlineData(23UL, 24UL)]
    [InlineData(ulong.MaxValue - 1, ulong.MaxValue)]
    public void AuthorityRevisionAdvancesExactlyOnce(ulong current, ulong expected)
    {
        var revision = new AuthorityRevision(current);
        Assert.True(revision.TryAdvance(out var next));
        Assert.Equal(new AuthorityRevision(expected), next);
        Assert.Equal(current, revision.Value);
    }

    [Fact]
    public void AuthorityExhaustionRefusesWithoutWrappingOrChangingTheValue()
    {
        var exhausted = new AuthorityRevision(ulong.MaxValue);
        Assert.False(exhausted.TryAdvance(out var refused));
        Assert.Equal(exhausted, refused);
        Assert.Equal(ulong.MaxValue, exhausted.Value);
    }

    private sealed class ControlledClock : IWorkshopCaptureClock
    {
        public ClockGeneration Generation => new(1);
        public long Now { get; set; } = 100_000_000;
        public bool Fail { get; set; }
        public WorkshopClockStamp Capture()
        {
            if (Fail) throw new ArgumentException("Injected native capture rejection.");
            var time = Now; Now += 10_000_000;
            return new(WorkshopClockDomain.SimulationMonotonic, Generation, new(time), new(100_000));
        }
    }

    [Fact]
    public async Task ClockFailureCannotSwapGpuOrRestampLastCommit()
    {
        var clock = new ControlledClock();
        await using var harness = Create(clock); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        await simulation.Run();
        var original = simulation.Committed;
        var commits = device.Commits;
        clock.Fail = true;
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Faulted, (await advance).Outcome);
        Assert.Equal(original, simulation.Committed);
        Assert.Equal(commits, device.Commits);
    }

    [Fact]
    public async Task NativeCaptureOccursOnPhysicalCommitAndNeverOnProjectionOrCancellation()
    {
        var clock = new ControlledClock();
        await using var harness = Create(clock); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var initial = simulation.Committed.Capture;
        await simulation.Run();
        Assert.Equal(initial, simulation.Committed.Capture);
        var advance = simulation.Advance().AsTask();
        device.CompleteAdvance(0); await advance;
        Assert.NotEqual(initial, simulation.Committed.Capture);
        var committed = simulation.Committed.Capture;
        await simulation.Pause(); await simulation.ResumeRun();
        Assert.Equal(committed, simulation.Committed.Capture);
        var reset = simulation.Reset().AsTask();
        simulation.CancelPending();
        Assert.Equal(committed, simulation.Committed.Capture);
        device.CompleteAdmission(0); await reset;
        simulation.StopSimulation(WorkshopRejection.Capacity);
        Assert.Equal(committed, simulation.Committed.Capture);
    }
    [Fact]
    public async Task OldTransportFailureCannotAbortNewerResetInstallation()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize(); await simulation.Run();
        var old = simulation.Advance().AsTask();
        installation.HoldNext = true;
        var reset = simulation.Reset().AsTask();
        device.CompleteAdmission(0);
        var resetOwner = installation.Active;
        Assert.NotNull(resetOwner);
        device.FailAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await old).Outcome);
        Assert.Equal(resetOwner, installation.Active);
        Assert.DoesNotContain(resetOwner.Value, installation.Aborted);
        installation.Complete(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await reset).Outcome);
        Assert.Equal(WorkshopSimulationPhase.Building, simulation.Phase);
    }

    [Fact]
    public async Task DisposedConfigureCannotPrepareOrInstallALateGpuCandidate()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var initial = simulation.Profile;
        var pending = simulation.Configure(CompiledSceneFixture.Compile(new(new(1), Settings with { Simulation = SimulationCadence.Hz240 }, WorkshopInstances.Empty)), new(2)).AsTask();
        await simulation.DisposeAsync();
        device.CompleteAdmission(0);
        Assert.Equal(WorkshopCommandOutcome.Superseded, (await pending).Outcome);
        Assert.Equal(1, installation.Calls);
        Assert.Equal(initial, simulation.Profile);
        Assert.Equal(WorkshopSimulationPhase.Disposed, simulation.Phase);
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60, 1800UL)]
    [InlineData(SimulationCadence.Hz120, 3600UL)]
    [InlineData(SimulationCadence.Hz240, 7200UL)]
    public async Task ConfiguredProfileCommitsAtomicallyThenPausesStepsAndCompletesAtItsOwnLimit(
        SimulationCadence cadence, ulong limit)
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var before = simulation.Profile;
        var settings = Settings with { Simulation = cadence };
        installation.HoldNext = true;
        var configure = simulation.Configure(CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)), new(3)).AsTask();
        device.CompleteAdmission(0);
        Assert.Equal(before, simulation.Profile);
        Assert.Equal(Settings, simulation.Scene.Settings);
        installation.Complete(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await configure).Outcome);
        Assert.Equal(cadence, simulation.Profile.Cadence);
        Assert.Equal(settings, simulation.Scene.Settings);
        Assert.Equal(WorkshopRejection.StaleGeneration, (await simulation.Configure(CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty)), new(2))).Reason);
        await simulation.Run();
        await simulation.Pause();
        var capture = simulation.Committed.Capture;
        Assert.Equal(WorkshopRejection.WrongPhase, (await simulation.Advance()).Reason);
        var step = simulation.StepOnce().AsTask();
        device.CompleteAdvance(0);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await step).Outcome);
        Assert.Equal(new SimulationTick(1), simulation.Committed.Tick);
        Assert.Equal(WorkshopSimulationPhase.Paused, simulation.Phase);
        Assert.NotEqual(capture, simulation.Committed.Capture);
        await simulation.ResumeRun();
        for (var tick = 1UL; tick < limit; tick++)
        {
            var advance = simulation.Advance().AsTask();
            device.CompleteAdvance(checked((int)tick));
            Assert.Equal(WorkshopCommandOutcome.Applied, (await advance).Outcome);
        }
        Assert.Equal(WorkshopRejection.WrongPhase, (await simulation.Advance()).Reason);
        await simulation.CompleteRun();
        Assert.Equal(WorkshopSimulationPhase.Completed, simulation.Phase);
        Assert.Equal(new SimulationTick(limit), simulation.Committed.Tick);
    }

    [Fact]
    public async Task TimerBearingStepInstallationRejectsAtomicallyAndResetCancelsCountdown()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = new WorkshopConstruction(new(2), Settings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1),0,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2),0,1,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(3), -3, 1, 0, 0, 0, 0, 1)),
            Connections:new(new WorkshopConnection(new(2),PortId.ActivationOut,new(3),PortId.ActivationIn,WorkshopConnectionDomain.Activation)));
        var admission = simulation.Construct(CompiledSceneFixture.Compile(construction)).AsTask(); device.CompleteAdmission(0); await admission;
        await simulation.Run(); await simulation.Pause();
        var before = simulation.Committed; var commits = device.Commits;
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction,new(1,2));
        var trigger = scene.Triggers[0];
        var collider = scene.Colliders.ToArray().First(value=>value.Body==trigger.Owner).Id;
        var occurrence = new ContactTriggerRead(trigger.Id,trigger.Owner,new GpuBodyId(1),1,collider,1,0f,new(1f));
        WorkshopRead Counting(WorkshopRead read)
        {
            var checkpoint = ActivationTestTicks.Advance(network, scene, new(read.Activations, read.Timers, read.Memory),
                [occurrence], read.Tick, []);
            network.ValidateRead(checkpoint, read.Tick, 4, scene);
            return read with { Activations = checkpoint.Activations, Timers = checkpoint.Timers, Memory = checkpoint.Memory };
        }
        installation.HoldNext = true;
        var rejected = simulation.StepOnce().AsTask(); device.CompleteAdvance(0,Counting);
        Assert.Equal(before,simulation.Committed); Assert.Equal(commits,device.Commits);
        installation.Pending[0].Completion.SetException(new WorkshopInstallationException());
        Assert.Equal(WorkshopRejection.Transport,(await rejected).Reason);
        Assert.Equal(before,simulation.Committed); Assert.Equal(commits,device.Commits);
        var accepted = simulation.StepOnce().AsTask(); device.CompleteAdvance(1,Counting); await accepted;
        Assert.Equal(ActivationTimerPhase.Counting,simulation.Committed.Timers[0].Phase);
        var counting = simulation.Committed;
        var pending = simulation.StepOnce().AsTask();
        var reset = simulation.Reset().AsTask(); device.CompleteAdmission(1); await reset;
        var restored = simulation.Committed;
        Assert.Equal(ActivationTimerPhase.Ready,restored.Timers[0].Phase);
        Assert.Equal(0ul,restored.Tick.Value); Assert.NotEqual(counting.Epoch,restored.Epoch);
        device.CompleteAdvance(2); Assert.Equal(WorkshopCommandOutcome.Superseded,(await pending).Outcome);
        Assert.Equal(restored,simulation.Committed);
    }

    // Story 9R.0: a failed installation (its cause carried inner) is a logged fault; a superseded one (no cause) is not.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnInstallationFailureCarryingACauseIsLoggedAndASupersededOneIsNot(bool failed)
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        using var errors = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        var previous = Console.Error;
        Console.SetError(errors);
        try
        {
            installation.HoldNext = true;
            var admission = simulation.Construct(CompiledSceneFixture.Compile(BallConstruction())).AsTask(); device.CompleteAdmission(0);
            installation.Pending[0].Completion.SetException(failed
                ? new WorkshopInstallationException(new IOException("installation cause"))
                : new WorkshopInstallationException());
            Assert.Equal(WorkshopRejection.Transport, (await admission).Reason);
        }
        finally { Console.SetError(previous); }
        var diagnostics = simulation.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().ToArray();
        Assert.Equal(failed ? 1 : 0, diagnostics.Length);
        if (failed)
        {
            Assert.Equal(FaultSite.Installation, diagnostics[0].Site);
            Assert.Contains("installation cause", diagnostics[0].Detail, StringComparison.Ordinal);
        }
        Assert.Empty(errors.ToString());
    }

    [Fact]
    public async Task PaidWorkStepInstallationRejectsAtomicallyAndResetRestoresPreload()
    {
        var installation = new ControlledInstallation();
        await using var harness = Create(installation: installation); var (simulation, device) = (harness.Simulation, harness.Device);
        await simulation.Initialize();
        var construction = new WorkshopConstruction(new(2), Settings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1),0,6,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bumper"),new(2),0,4,0,0,0,0,1)));
        var admission = simulation.Construct(CompiledSceneFixture.Compile(construction)).AsTask(); device.CompleteAdmission(0); await admission;
        await simulation.Run(); await simulation.Pause();
        var before = simulation.Committed; var commits = device.Commits;
        // The read carries the owner's stores alone (Story 9A.23 D9: the hit's occurrence row is the device's private ledger): a paid
        // hit releasing 16 J of the default Bumper's 64 J preload (CAT-015 §8, 1 kg · (8 m/s)²) leaves 48 J, an accountable advance.
        WorkshopRead Paid(WorkshopRead read) => read with {
            ContactWorks = new(new[] { read.ContactWorks[0] with { OccurrenceCount=1 } }),
            EnergyStores = new(new[] { read.EnergyStores[0] with { Balance=new(48, 0f), Released=new(16), CommitReleased=new(16), Transactions=1 } }) };
        installation.HoldNext = true;
        var rejected = simulation.StepOnce().AsTask(); device.CompleteAdvance(0,Paid);
        Assert.Equal(before,simulation.Committed); Assert.Equal(commits,device.Commits);
        installation.Pending[0].Completion.SetException(new WorkshopInstallationException());
        Assert.Equal(WorkshopRejection.Transport,(await rejected).Reason);
        Assert.Equal(before,simulation.Committed); Assert.Equal(commits,device.Commits);
        var accepted = simulation.StepOnce().AsTask(); device.CompleteAdvance(1,Paid); await accepted;
        Assert.Equal(1u,simulation.Committed.ContactWorks[0].OccurrenceCount);
        Assert.Equal(48,simulation.Committed.EnergyStores[0].Energy.Value);
        var spent = simulation.Committed;
        var pending = simulation.StepOnce().AsTask();
        var reset = simulation.Reset().AsTask(); device.CompleteAdmission(1); await reset;
        var restored = simulation.Committed;
        Assert.Equal(0u,restored.ContactWorks[0].OccurrenceCount);
        Assert.Equal(64,restored.EnergyStores[0].Energy.Value);
        Assert.Equal(0,restored.EnergyStores[0].Supplied.Value);
        Assert.Equal(0ul,restored.Tick.Value); Assert.NotEqual(spent.Epoch,restored.Epoch);
        device.CompleteAdvance(2); Assert.Equal(WorkshopCommandOutcome.Superseded,(await pending).Outcome);
        Assert.Equal(restored,simulation.Committed);
    }

    private sealed class ControlledInstallation : IWorkshopInstallation
    {
        public bool HoldNext { get; set; }
        public int Retirements { get; private set; }
        public int Calls { get; private set; }
        public CommandSequence? Active { get; private set; }
        public List<(CommandSequence Owner, TaskCompletionSource Completion)> Pending { get; } = [];
        public List<CommandSequence> Aborted { get; } = [];
        public ValueTask Prepare(CommandSequence owner, WorkshopRead read, ICompiledScene construction,
            WorkshopGpuProfile profile, WorkshopSimulationPhase phase)
        {
            Calls++;
            if (!HoldNext) return ValueTask.CompletedTask;
            HoldNext = false; Active = owner;
            var completion = new TaskCompletionSource();
            Pending.Add((owner, completion));
            return new(completion.Task);
        }
        public void Complete(int index) => Pending[index].Completion.SetResult();
        public void Abort(CommandSequence owner) { Aborted.Add(owner); if (Active == owner) Active = null; }
        public void Retire() { Retirements++; Active = null; }
    }


    private static WorkshopRead ChangeOnlyBody(WorkshopRead read, Func<PhysicsBodyRead, PhysicsBodyRead> change)
    {
        Assert.Equal(1, read.Bodies.Count);
        return read with { Bodies = new(new[] { change(read.Bodies[0]) }) };
    }

    private sealed class ControlledDevice : IWorkshopGpuDevice
    {

        public readonly List<Admission> Admissions = [];
        private readonly List<(WorkshopRead Source, CommandSequence Sequence, TaskCompletionSource<WorkshopGpuCandidate> Completion)> _advances = [];
        public int Disposals { get; private set; }
        public int Commits { get; private set; }
        private bool _initializing = true;
        public bool HoldStartup { get; init; }
        public ValueTask<WorkshopGpuCandidate> Admit(ICompiledScene construction, SimulationEpoch epoch, WorkshopGpuProfile profile, CommandSequence sequence)
        {
            profile.Validate();
            Assert.Equal(construction.Settings.Simulation, profile.Cadence);
            if (_initializing && !HoldStartup) { _initializing = false; return ValueTask.FromResult(new WorkshopGpuCandidate(sequence, Initial(construction, epoch))); }
            var completion = new TaskCompletionSource<WorkshopGpuCandidate>();
            Admissions.Add(new(construction, epoch, sequence, completion));
            return new(completion.Task);
        }
        /// <summary>The controls each Advance handed the device, in request order.</summary>
        public readonly List<WorkshopTickControls> Controls = [];
        public ValueTask<WorkshopGpuCandidate> Advance(WorkshopRead source, CommandSequence sequence, WorkshopTickControls controls)
        {
            Controls.Add(controls);
            var completion = new TaskCompletionSource<WorkshopGpuCandidate>();
            _advances.Add((source, sequence, completion));
            return new(completion.Task);
        }
        /// <summary>Answers Admit <paramref name="index"/> with the scene's admission read; <paramref name="transform"/> then changes it.</summary>
        public void CompleteAdmission(int index, Func<WorkshopRead, WorkshopRead>? transform = null)
        {
            var request = Admissions[index];
            var read = Initial(request.Construction, request.Epoch);
            request.Completion.SetResult(new(request.Sequence, transform is null ? read : transform(read)));
        }
        public static WorkshopRead Initial(ICompiledScene construction, SimulationEpoch epoch)
        {
            var scene = construction.Physics;
            var bytes = PhysicsGpuAbi.Admission(scene, epoch,
                new(construction.Settings.Simulation, PhysicalStepProfile.Canonical480Hz, new(1)));
            var network = construction.Activation;
            return new(epoch, new(0), PhysicsGpuAbi.ReadPhysicalRevision(bytes), PhysicsGpuAbi.ReadDynamicBodies(bytes),
                Activations: network.Clear(), Timers: network.ClearTimers(),
                ContactWorks: PhysicsGpuAbi.ReadContactWorks(bytes, PhysicsInteractionSnapshot.Empty).Stores, Electrical: PhysicsGpuAbi.ReadElectrical(bytes),
                Presentation: PhysicsGpuAbi.ReadPresentation(bytes, PhysicsTickInputs.Admission with { Guides = scene.RopeGuides.ToArray() }, admission: true),
                DriveTargets: PhysicsGpuAbi.ReadDriveTargets(bytes), EnergyStores: new(PhysicsGpuAbi.ReadEnergyStores(bytes)));
        }
        public void FailAdvance(int index) => _advances[index].Completion.SetException(new InvalidOperationException("Injected old transport failure."));
        /// <summary>Answers Advance <paramref name="index"/> as the engine would: the next tick of the source, committing the drive
        /// targets and source enables its tick controls carried (the tick's supply step applies the held enable on every committed
        /// step); <paramref name="transform"/> then changes that candidate.</summary>
        public void CompleteAdvance(int index, Func<WorkshopRead, WorkshopRead>? transform = null)
        {
            var (source, sequence, completion) = _advances[index];
            var tick = source.Tick.Value + 1;
            var targets = Controls[index].DriveTarget;
            var enables = Controls[index].SourceEnable;
            var read = source with
            {
                Revision = default,
                Tick = new(tick),
                PhysicalRevision = new(source.PhysicalRevision.Value + 1),
                Bodies = new(Enumerable.Range(0, source.Bodies.Count).Select(i =>
                    source.Bodies[i] with { Body = source.Bodies[i].Body with { Tick = tick } }).ToArray()),
                DriveTargets = new(Enumerable.Range(0, source.DriveTargets.Count).Select(i =>
                    source.DriveTargets[i] with { TargetSpeed = targets[i] }).ToArray()),
                Electrical = new(Enumerable.Range(0, source.Electrical.Count).Select(i =>
                    source.Electrical[i] with { Enabled = enables[i] }).ToArray())
            };
            completion.SetResult(new(sequence, transform is null ? read : transform(read)));
        }
        public void Commit(CommandSequence sequence) { Commits++; }
        public void Discard(CommandSequence sequence) { }
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
        public sealed record Admission(ICompiledScene Construction, SimulationEpoch Epoch, CommandSequence Sequence,
            TaskCompletionSource<WorkshopGpuCandidate> Completion);
    }
}
