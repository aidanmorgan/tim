using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-WAY-INSTALL: physics commits alone. Installs never wait for, and are never faulted by, a presentation
/// consumer (contract spec-engine-one-way-install.md, rows OW-1 to OW-4 and OW-8). OW-4 places real parts in a
/// <see cref="MachineWorld"/>, so the class shares the native scene collection.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class OneWayInstallTests(NativeSceneFixture godot)
{
    public enum FirstSamplePart { Balloon, Battery }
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
    /// and the ticks of the ring are read, as in the real Animation worker's turn. Defects excluded: a returning consumer
    /// stuck on an old epoch, refusing a Pause it reaches with reads missed, replaying a stale read, taking a read before its Commit, or
    /// crashing on a retired install's read. Control: a Pause Prepare whose endpoint does not follow the adopted read (captured one
    /// nanosecond before it) is refused. Identities and epochs are exact. The drawn values are evaluated by the production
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
        foreach (var read in reads.SkipLast(2)) harness.Animation.Commit(read.Response.Read, read.Read);
        _ = harness.Animation.TakeBatches();
        harness.DeliverAnimationRead(newest);
        Assert.Empty(harness.Animation.TakeBatches()); // The Run is prepared and not committed: its ticks wait in the ring.
        harness.DeliverAnimationControl(controls[5]);
        harness.Animation.Turn(new(harness.Time.Nanoseconds));
        // Every animation pulse up to the newest tick is evaluated: at most one 60 Hz pulse remains, two ticks.
        var shown = RuntimeTestServices.Core.Codecs.Animation.ReadChannels(harness.Animation.TakeBatches()[^1]).Moment.Ordinal;
        var reached = newest.Response.Read.Tick.Value * settings.PhysicalStepsPerCommit;
        Assert.InRange(shown, reached - PhysicalTime.Frequency / 60 + 1, reached);
        Assert.Equal("Physical publication identity must advance within the session.",
            Assert.Throws<ArgumentException>(() => harness.Animation.Read(supplied.Read)).Message);
        // The Pause Prepare names an endpoint later than the read this consumer adopted; it follows that read, so it is accepted below.
        // Control: the same Prepare with its endpoint captured one nanosecond before the adopted read does not follow it and is refused.
        const int EndpointOffset = WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes;
        var pause = WorkshopWireFlatBuffers.DecodeResponse(controls[6].AsSpan(EndpointOffset));
        Assert.True(pause.Read.Tick.Value > newest.Response.Read.Tick.Value, "precondition: the consumer lags the Pause endpoint");
        var adoptedCapture = newest.Response.Read.Capture!.Value;
        var regressed = WorkshopWireFlatBuffers.EncodeResponse(pause with
        {
            Read = pause.Read with { Capture = pause.Read.Capture!.Value with { Time = new(adoptedCapture.Time.Value - 1) } }
        });
        Assert.Equal(controls[6].Length - EndpointOffset, regressed.Length);
        var notFollowing = controls[6].ToArray();
        regressed.CopyTo(notFollowing, EndpointOffset);
        Assert.Equal("Animation playback Prepare changes the committed timed endpoint.",
            Assert.Throws<ArgumentException>(() => harness.DeliverAnimationControl(notFollowing)).Message);
        harness.DeliverAnimationControl(controls[6]);
        harness.DeliverAnimationControl(controls[7]);
        Assert.Equal(generation, harness.Animation.EventEpoch);
        Assert.True(retiredNewest.Response.Publication.Value > newest.Response.Publication.Value);
        _ = harness.Animation.TakeBatches();
        harness.DeliverAnimationRead(retiredNewest);
        Assert.Empty(harness.Animation.TakeBatches()); // The Pause already holds its endpoint.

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
    /// excluded: a lagging renderer faulting when a puzzle run completes, or drawing a tick of the Run after its end. Identities
    /// exact.</summary>
    [Fact]
    public async Task ALaggingConsumerAdoptsTheRunsCompletion()
    {
        var reads = new List<WorkshopPhysicalPublication>();
        var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 };
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings, h => h.AnimationReadDelivery = reads.Add);
        Require(await harness.Execute(WorkshopCommandKind.Construct, TennisBallTests.Scene(TennisBallTests.Ball(y: 3)) with { Settings = settings }));
        Require(await harness.Execute(WorkshopCommandKind.Run));
        await harness.Advance(2);
        foreach (var read in reads) harness.DeliverAnimationRead(read);
        var adopted = reads.Count;
        await harness.Advance(checked((int)(settings.RunTickLimit - harness.Committed.Tick.Value)));
        Assert.True(reads.Count - adopted >= 3, "precondition: the consumer is several publications behind");
        var lagging = reads[adopted];

        var completed = await harness.CompleteRun();
        Assert.Equal(WorkshopSimulationPhase.Completed, completed.Phase);
        Assert.Equal(settings.RunTickLimit, completed.Read.Tick.Value);
        Assert.All(reads, read => Assert.Equal(WorkshopSimulationPhase.Running, read.Response.Phase)); // the completion is no tick
        _ = harness.Animation.TakeBatches();
        harness.DeliverAnimationRead(lagging);
        Assert.Empty(harness.Animation.TakeBatches());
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

    /// <summary>OW-4. Real Balloon and Battery parts placed through <see cref="MachineWorld"/> on the production browser client
    /// (<see cref="WorkshopActivationAnimationTests.NativeClient"/>). No Animation worker sample is emitted or admitted, so every drawn value
    /// comes from the install alone. Defect excluded: an installed part flashing its zero-input art after construction and after Reset
    /// until the Animation worker's first sample (an envelope at 0.0625 m, unlit marks on a charged Battery). Balloon oracle: the compiled
    /// collider's radius, read from the installed scene; 0.1 mm is the preparation bound of
    /// <c>BalloonTests.NondefaultLiftAndStrongDragChangeStandardMotion</c> for the same radius (a larger error draws the envelope visibly
    /// inside or outside the surface a ball touches). Battery oracle: each charge mark at its declared <c>To</c> end when
    /// <c>initial_charge</c> is at least its declared <c>Threshold</c>, else at its <c>From</c> end (the store starts at capacity ×
    /// <c>initial_charge</c>); half an 8-bit colour step is invisible, while the two ends are tens of steps apart. Charge 0 is the
    /// boundary: every mark draws its <c>From</c> end, the rest projection. Before Reset every checked binding is overdrawn with a value
    /// matching neither end, as a Run's Animation sample would be, so the Reset rows prove that the install redraws it.</summary>
    [Theory]
    [InlineData(FirstSamplePart.Balloon, .18f)]
    [InlineData(FirstSamplePart.Balloon, .36f)]
    [InlineData(FirstSamplePart.Balloon, .5f)]
    [InlineData(FirstSamplePart.Battery, 1f)]
    [InlineData(FirstSamplePart.Battery, .6f)]
    [InlineData(FirstSamplePart.Battery, 0f)]
    public async Task InstalledBindingsDrawTheirFirstCommittedSample(FirstSamplePart kind, float value)
    {
        const float Radius = 1e-4f, Colour = .5f / 255f;
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var world = RuntimeTestServices.CreateWorld();
        world.Registry.Load();
        godot.Tree.Root.AddChild(world);
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(transport.Client));
            var instance = kind == FirstSamplePart.Balloon
                ? BalloonTests.Balloon(y: 5, radius: value)
                : PlacedParts.Battery(new(1), 0, 3, 0, initialCharge: value);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                (await world.ReplaceConstruction(TennisBallTests.Scene(instance))).Result);
            var part = Assert.Single(world.Parts);
            var bindings = DeclaredPhysics.Of(instance.PartId).Presentation.Bindings;
            var driver = kind == FirstSamplePart.Balloon ? PresentationDriver.CommittedGasRadius : PresentationDriver.CommittedCharge;
            var checkedBindings = Enumerable.Range(0, bindings.Count).Where(i => bindings[i].Driver == driver).ToArray();
            Assert.NotEmpty(checkedBindings);
            void AssertDrawn(string state)
            {
                if (kind == FirstSamplePart.Balloon)
                {
                    var collider = Assert.Single(transport.InstalledScene.Physics.Colliders.ToArray(), c => c.Body == instance.Id).Radius.Value;
                    var envelope = part.GetNode<Godot.Node3D>("Envelope").Scale.X;
                    Assert.True(MathF.Abs(envelope - collider) <= Radius,
                        $"radius {value}, {state}: the envelope is drawn at {envelope} m, not at its collider's {collider} m");
                    return;
                }
                foreach (var i in checkedBindings)
                {
                    var binding = bindings[i];
                    var lit = value >= binding.Threshold;
                    var colour = ((Godot.StandardMaterial3D)part.GetNode<Godot.MeshInstance3D>(binding.Node).MaterialOverride).AlbedoColor;
                    var drawn = binding.Property switch
                    {
                        PresentationProperty.AlbedoRed => colour.R,
                        PresentationProperty.AlbedoGreen => colour.G,
                        PresentationProperty.AlbedoBlue => colour.B,
                        _ => throw new ArgumentOutOfRangeException(nameof(kind), binding.Property, "Unexpected Battery mark channel.")
                    };
                    var expected = lit ? binding.To : binding.From;
                    Assert.True(MathF.Abs(drawn - expected) <= Colour,
                        $"charge {value}, {state}: {binding.Node} {binding.Property} is drawn at {drawn}, not its {(lit ? "lit" : "unlit")} end {expected}");
                }
            }
            AssertDrawn("construction");
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.RunWorkshop()).Result.Outcome);
            await transport.Advance(30);
            foreach (var i in checkedBindings)
                part.ApplyDeclaredProperty(i, RuntimeTestServices.Core.Presentation.ValueFor(bindings[i].Property, (bindings[i].From + bindings[i].To) / 2));
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ResetWorkshop()).Result.Outcome);
            AssertDrawn("after Reset");
            Assert.Empty(godot.Errors.Drain());
        }
        finally { godot.Tree.Root.RemoveChild(world); world.Free(); }
    }

    /// <summary>D8 (a): a followed binding starts at its first committed sample. A powered Clock runs a quarter of its 1 s period, and an
    /// evaluator is installed at that committed read; with no later read the follow holds its target, so its sample long after equals
    /// that target. Defect excluded: a followed binding easing in from the zero-input projection after every install. Control: the
    /// target is far from the zero-input projection, so a follow that eased in would start the whole distance away. 1 mrad (0.06°) is
    /// invisible on the swinging pendulum.</summary>
    [Fact]
    public async Task AFollowStartsAtItsFirstCommittedSample()
    {
        const float Angle = 1e-3f;
        var battery = PlacedParts.Battery(new(1), -2, 0, 0);
        var clock = PlacedParts.Clock(new(2), 0, 0, 0, 0, 0, 0, 1, 1.0f);
        await using var harness = await WorkshopIntegrationHarness.Running(new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new([battery, clock]), Connections: new([new(battery.Id, new PortId("Supply"), clock.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)])));
        await harness.Advance(30);
        var read = harness.Committed;
        var scene = harness.Simulation.Scene;
        var phase = scene.Presentation.Single(track => track.Owner == clock.Id &&
            track.Declaration.Driver == PresentationDriver.CommittedOscillatorPhase);
        Assert.Equal(PresentationCurve.ExponentialFollow, phase.Declaration.Curve);
        var endpoint = new WorkshopResponse(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read, new(101, 206), new(1), new(1), new(1), new(1), new(read.Tick.Value));
        var evaluator = new WorkshopDeclaredPresentation(new AnimationServices(), scene, endpoint);
        float Sample(double seconds) => evaluator.Advance(AnimationTestTime.Seconds(seconds))
            .Single(sample => sample.Owner == clock.Id && sample.Binding == phase.Binding).Value.Number;
        var installed = Sample(read.Tick.Value / 120.0);
        var held = Sample(read.Tick.Value / 120.0 + 10);
        Assert.True(MathF.Abs(installed - held) <= Angle, $"the follow starts at {installed} rad, not its committed target {held} rad");
        var zeroInput = PresentationDriverRules.InitialValue(phase.Declaration);
        Assert.True(MathF.Abs(held - zeroInput) > 100 * Angle, $"the committed target {held} rad is indistinguishable from the zero input");
    }

    /// <summary>D8 (a): a timed endpoint clip is seated at the end its first committed sample selects. A powered Clock pulses a Counter
    /// once (tick 120), and an evaluator is installed at the next committed read; the Counter's indicator, a 0.1 s SmoothStep clip on its
    /// count, is drawn at its settled end from the first sample, with no ramp. Defect excluded: a lit indicator fading in from unlit
    /// after every install. Control: the settled end is far from the declared unlit end, so a clip animating in would start tens of
    /// colour steps away. An error within half an 8-bit colour step is invisible.</summary>
    [Fact]
    public async Task AnEndpointClipIsSeatedAtItsFirstCommittedSample()
    {
        const float Colour = .5f / 255f;
        var battery = PlacedParts.Battery(new(1), -3, 3, 0);
        var clock = PlacedParts.Clock(new(2), 0, 3, 0, 0, 0, 0, 1, 1f);
        var counter = PlacedParts.Counter(new(3), 3, 3, 0, 0, 0, 0, 1, 3);
        await using var harness = await WorkshopIntegrationHarness.Running(new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(battery, clock, counter),
            Connections: new(new WorkshopConnection(battery.Id, new PortId("Supply"), clock.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new WorkshopConnection(clock.Id, new PortId("ActivationOut"), counter.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation))));
        await harness.Advance(121);
        var scene = harness.Simulation.Scene;
        var indicator = scene.Presentation.Single(track => track.Owner == counter.Id && track.Binding == 0);
        Assert.Equal((PresentationDriver.CommittedCount, PresentationCurve.SmoothStep, true),
            (indicator.Declaration.Driver, indicator.Declaration.Curve, indicator.Declaration.Duration > 0));
        var evaluator = new WorkshopDeclaredPresentation(new AnimationServices(), scene, harness.Latest);
        float Sample(double seconds) => evaluator.Advance(AnimationTestTime.Seconds(seconds))
            .Single(sample => sample.Owner == counter.Id && sample.Binding == indicator.Binding).Value.Number;
        var start = harness.Committed.Tick.Value / 120.0;
        var installed = Sample(start);
        var settled = Sample(start + 2 * indicator.Declaration.Duration);
        Assert.True(MathF.Abs(installed - settled) <= Colour, $"the indicator starts at {installed}, not its settled end {settled}");
        Assert.True(MathF.Abs(settled - indicator.Declaration.From) > 20 * Colour,
            $"the settled end {settled} is indistinguishable from the unlit end {indicator.Declaration.From}");
    }

    /// <summary>A Reset out of a Run the consumer lags names an authored endpoint that does not follow its adopted read, so the ticks
    /// the world committed since the Run's install are unobserved. Defect excluded: a lagging consumer accepting any authority revision
    /// for such a Prepare. The revision stays bounded by the Run's tick limit. Refused: a revision above every tick the Run could have
    /// committed plus every command the sequence gap could carry. Control: the real Reset Prepare is accepted and commits. Exact.</summary>
    [Fact]
    public async Task AResetOutOfALaggedRunKeepsItsAuthorityBound()
    {
        const int EndpointOffset = WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes;
        var controls = new List<byte[]>();
        var reads = new List<WorkshopPhysicalPublication>();
        var settings = WorkshopCadenceSettings.Default();
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings, h =>
        {
            h.ScheduleControl = (bytes, recipient) => { if (recipient == WorkshopRuntimeRole.Animation) controls.Add(bytes); };
            h.AnimationReadDelivery = reads.Add;
        });
        Require(await harness.Execute(WorkshopCommandKind.Construct, TennisBallTests.Scene(TennisBallTests.Ball(y: 3))));
        Require(await harness.Execute(WorkshopCommandKind.Run));
        await harness.Advance(2);
        Assert.Equal(6, controls.Count);
        foreach (var control in controls) harness.DeliverAnimationControl(control);
        var adopted = reads[^1].Response;
        foreach (var read in reads) harness.DeliverAnimationRead(read);
        await harness.Advance(10);
        Require(await harness.Execute(WorkshopCommandKind.Reset));
        Assert.Equal(8, controls.Count);

        var owner = WorkshopWireFlatBuffers.DecodeResponse(controls[4].AsSpan(EndpointOffset));
        var reset = WorkshopWireFlatBuffers.DecodeResponse(controls[6].AsSpan(EndpointOffset));
        Assert.True(reset.Read.Tick.Value < adopted.Read.Tick.Value, "precondition: the Reset endpoint does not follow the adopted read");
        var gap = reset.Sequence.Value - owner.Sequence.Value - 1;
        var unbounded = owner.Read.Revision.Value + (settings.RunTickLimit - owner.Read.Tick.Value) + gap + 2;
        var encoded = WorkshopWireFlatBuffers.EncodeResponse(reset with { Read = reset.Read with { Revision = new(unbounded) } });
        Assert.Equal(controls[6].Length - EndpointOffset, encoded.Length);
        var overreaching = controls[6].ToArray();
        encoded.CopyTo(overreaching, EndpointOffset);
        Assert.Equal("Animation Prepare authority contradicts its committed command and observed progress.",
            Assert.Throws<ArgumentException>(() => harness.DeliverAnimationControl(overreaching)).Message);
        harness.DeliverAnimationControl(controls[6]);
        harness.DeliverAnimationControl(controls[7]);
        Assert.Equal(harness.Schedule.World.WorldGeneration, harness.Animation.EventEpoch);
    }

    /// <summary>A consumer's pulse floor passes between cadences as master time. The consumer applied its last pulse at t ≈ 100 s and
    /// the next installation was committed 50 ms before that (the consumer kept going at the old rate until its Commit). Defects
    /// excluded: comparing ordinals counted at different rates, which freezes a consumer for t × (old/new − 1) after a change to a
    /// lower rate (300 s for 120 → 30 Hz), and applying a moment twice after a change to a higher rate. The next pulse falls strictly
    /// after the last applied moment and within one new-rate period of it (Deadline rounds up, so the bound is the period rounded
    /// up to a whole nanosecond). Control: at an unchanged rate the floor is the last applied ordinal itself.</summary>
    [Theory]
    [InlineData(120u, 30u)]
    [InlineData(60u, 60u)]
    [InlineData(30u, 120u)]
    public void AnInstalledFloorPassesBetweenRatesAsMasterTime(uint appliedHz, uint installedHz)
    {
        var scheduling = RuntimeTestServices.Core.Scheduling;
        PulseRate appliedRate = new(appliedHz, 1), installedRate = new(installedHz, 1);
        var applied = scheduling.Due(appliedRate, new(100_000_000_000));
        var appliedAt = scheduling.Deadline(appliedRate, applied);
        var floor = scheduling.InstalledFloor(installedRate, new(appliedAt.Value - 50_000_000), appliedAt);
        var next = scheduling.Deadline(installedRate, new(floor.Value + 1));
        var period = (1_000_000_000L + installedHz - 1) / installedHz;
        Assert.InRange(next.Value - appliedAt.Value, 1, period);
        if (appliedHz == installedHz) Assert.Equal(applied, floor);
    }

    /// <summary>Two cadence changes, 120 → 30 → 120 Hz, commit with nothing applied between them, and the consumer lags both
    /// installations. The last applied moment, pulse 1201 at 120 Hz, lies off the 30 Hz grid. Defect excluded: carrying the 30 Hz
    /// floor into the second change, which drops up to one 120 Hz period and evaluates pulse 1201 again (the animation batch accepts an
    /// equal moment, so the consumer would present a duplicated cosmetic sample). The consumer carries the applied moment itself, so after both changes the next
    /// pulse falls strictly after it. Exact.</summary>
    [Fact]
    public void TwoCadenceChangesWithNothingAppliedBetweenNeverRepeatAMoment()
    {
        var scheduling = RuntimeTestServices.Core.Scheduling;
        PulseRate fast = new(120, 1), slow = new(30, 1);
        var appliedAt = scheduling.Deadline(fast, new(1201));
        Assert.NotEqual(appliedAt, scheduling.Deadline(slow, scheduling.Due(slow, appliedAt)));
        var firstInstall = new MasterTimeNanoseconds(appliedAt.Value - 100_000_000);
        var slowFloor = scheduling.InstalledFloor(slow, firstInstall, appliedAt);
        Assert.True(scheduling.Deadline(slow, new(slowFloor.Value + 1)).Value > appliedAt.Value);
        var fastFloor = scheduling.InstalledFloor(fast, new(firstInstall.Value + 1), appliedAt);
        Assert.Equal(1201UL, fastFloor.Value);
        Assert.True(scheduling.Deadline(fast, new(fastFloor.Value + 1)).Value > appliedAt.Value);
    }

    /// <summary>B1 through the production browser client: frames are presented at the first cadence until t ≈ 100 s, then
    /// ConfigureCadence installs the second. Defect excluded: a presentation freeze of t × (old/new − 1) after the change (300 s for
    /// 120 → 30 Hz). The Configure endpoint presents within one new-rate period plus one harness frame step (20 ms). Control: the
    /// same rate before and after. Boundary: a change to a higher rate presents just as promptly.</summary>
    [Theory]
    [InlineData(PresentationCadence.Hz120, PresentationCadence.Hz30)]
    [InlineData(PresentationCadence.Hz60, PresentationCadence.Hz60)]
    [InlineData(PresentationCadence.Hz30, PresentationCadence.Hz120)]
    public async Task ACadenceChangePresentsItsNextFrameWithinOneNewPeriod(PresentationCadence before, PresentationCadence after)
    {
        const double FrameStepMilliseconds = 20;
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        var client = session.Client;
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(new(1), 0, 1, 0))));
        var first = WorkshopCadenceSettings.Default() with
        {
            Presentation = before, PresentationRate = Rate(before), Animation = AnimationCadence.Hz120
        };
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: first)).Applicable);
        session.AdvanceWorkerClock(100_000_000_000);
        session.AdvanceBrowserClockTo(session.WorkerNow());
        Assert.True(session.Frame(out _), "precondition: a frame is presented at the first cadence at t ≈ 100 s");

        var second = first with { Presentation = after, PresentationRate = Rate(after), Animation = AnimationCadence.Hz30 };
        Assert.True((await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: second)).Applicable);
        session.AdvanceBrowserClockTo(session.WorkerNow());
        var frames = (int)Math.Ceiling(1000.0 / (double)Rate(after).Numerator / FrameStepMilliseconds) + 1;
        var presented = false;
        for (var frame = 0; frame < frames && !presented; frame++)
            presented = session.Frame(out _);
        Assert.True(presented, $"no frame was presented within {frames} frames ({frames * FrameStepMilliseconds} ms) of the change to {after}");

        static PulseRate Rate(PresentationCadence cadence) => cadence switch
        {
            PresentationCadence.Hz30 => new(30, 1),
            PresentationCadence.Hz60 => new(60, 1),
            PresentationCadence.Hz120 => new(120, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(cadence))
        };
    }

    private static void Require(WorkshopResponse response) =>
        Assert.True(response.Result == new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            $"{response.Kind} returned {response.Result.Outcome}/{response.Result.Reason}");
}
