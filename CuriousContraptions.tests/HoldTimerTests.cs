using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Signal;
using Godot;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

public sealed class HoldTimerTests
{
    internal static readonly PartId Kind = new("hold_timer");
    internal static WorkshopGenericInstance Part(float seconds = 2f) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind, new(3), 3, 2, 0, 0, 0, 0, 1,
            new([new(new ParameterId("hold_seconds"), seconds)]));
    private static WorkshopConnection Signal(ulong from, ulong to) =>
        new(new(from), PortId.ActivationOut, new(to), PortId.ActivationIn, WorkshopConnectionDomain.Activation);
    private static WorkshopConnection Power(ulong from, ulong to) =>
        new(new(from), PortId.Supply, new(to), PortId.PowerIn, WorkshopConnectionDomain.Electrical);
    internal static ActivationTimerState State(WorkshopRead read) =>
        Enumerable.Range(0, read.Timers.Count).Select(i => read.Timers[i]).Single(row => row.Node == SignalTestNodes.Only(read.Activations, new(3)));
    private static ActuatorDriveRead Blade(WorkshopRead read) =>
        read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == 5);
    private static float Travel(WorkshopRead read) => Blade(read).Coordinate;
    private static bool Powered(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == 5).SupplyClosed;

    internal static WorkshopConstruction Construction(float seconds, bool supply = true, bool delayed = false)
    {
        IWorkshopInstance[] parts =
        [
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1),0,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2),0,1,0,0,0,0,1),
            Part(seconds),
            PlacedParts.Battery(new(4), 6, 3, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(5),9,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"),new(6),-3,2,0,0,0,0,1,
                new([new(new ParameterId("delay_seconds"),.1f)]))
        ];
        var links = delayed ? new WorkshopConnections(Signal(2,6),Signal(6,3),Power(3,5))
            : new WorkshopConnections(Signal(2,3),Power(3,5));
        if (supply) links = links.With(Power(4,3));
        return new(new(2),WorkshopCadenceSettings.Default(),new(parts),Connections:links);
    }


    [Theory]
    [InlineData(SimulationCadence.Hz240, 480UL)]
    [InlineData(SimulationCadence.Hz60, 120UL)]
    public async Task ResetThenCadenceChangeUsesTheNewCompiledTimerDuration(SimulationCadence cadence, ulong duration)
    {
        await using var world = await WorkshopIntegrationHarness.Building(Construction(2f));
        await world.Run();
        for (var tick = 0; tick < 10 * (int)world.Construction.Settings.SimulationRate.Numerator &&
            State(world.Committed).Phase != ActivationTimerPhase.Counting; tick++)
            await world.Advance(1);
        Assert.Equal(ActivationTimerPhase.Counting, State(world.Committed).Phase);
        Assert.Equal(240UL, State(world.Committed).DueTick - State(world.Committed).StartedTick);
        await world.Reset();
        var previous = world.Simulation.Scene;
        var changed = world.Construction.Settings with { Simulation = cadence };
        Assert.Equal(WorkshopCommandOutcome.Applied,
            (await world.Execute(WorkshopCommandKind.ConfigureCadence, settings: changed)).Result.Outcome);
        Assert.Equal(previous.Revision, world.Simulation.Scene.Revision);
        Assert.NotEqual(previous.Identity, world.Simulation.Scene.Identity);
        await world.Run();
        for (var tick = 0; tick < 10 * (int)changed.SimulationRate.Numerator &&
            State(world.Committed).Phase != ActivationTimerPhase.Counting; tick++)
            await world.Advance(1);
        var started = State(world.Committed);
        Assert.Equal(ActivationTimerPhase.Counting, started.Phase);
        Assert.Equal(duration, started.DueTick - started.StartedTick);
        // The physical trigger starts the timer after this tick's supply evaluation.
        Assert.False(Powered(world.Committed));
        await world.Advance(1);
        Assert.Equal(ActivationTimerPhase.Counting, State(world.Committed).Phase);
        Assert.True(Powered(world.Committed));
        await world.Advance(checked((int)(started.DueTick - world.Committed.Tick.Value)));
        Assert.Equal(ActivationTimerPhase.Ready, State(world.Committed).Phase);
        Assert.False(Powered(world.Committed));
        await world.Reset();
        Assert.Equal(ActivationTimerPhase.Ready, State(world.Committed).Phase);
    }

    [Theory]
    [InlineData(.1f,12)]
    [InlineData(2f,240)]
    [InlineData(12f,1440)]
    [InlineData(.1234567f,15)]
    public async Task PhysicalTriggerHoldsExactWindowWithoutGeneratingSupply(float seconds, int ticks)
    {
        var construction = Construction(seconds);
        var (built,reads,reset,_) = await WorkshopIntegrationHarness.ObserveReset(construction,ticks+110);
        var first = reads.First(read => State(read).Phase == ActivationTimerPhase.Counting);
        var state = State(first);
        Assert.Equal((ulong)ticks,state.DueTick-state.StartedTick);
        Assert.All(reads.Where(read=>read.Tick.Value>state.StartedTick && read.Tick.Value<state.DueTick),read=>Assert.True(Powered(read)));
        var expired = reads.Single(read=>read.Tick.Value==state.DueTick);
        Assert.Equal(ActivationTimerPhase.Ready,State(expired).Phase);
        Assert.False(Powered(expired));
        Assert.All(reads.Where(read=>read.Tick.Value>=state.DueTick),read=>Assert.False(Powered(read)));
        Assert.All(reads,read=>Assert.Equal(ActivationPhase.Clear,
            Enumerable.Range(0,read.Activations.Count).Select(i=>read.Activations[i]).Single(row=>row.Owner.Value==3).Phase));
        NoFixedCapacityTests.AssertSameState(built,reset,"rearming timed contact Reset");

        var (_,control,_,_) = await WorkshopIntegrationHarness.ObserveReset(Construction(seconds,supply:false),ticks+110);
        Assert.Contains(control,read=>State(read).Phase==ActivationTimerPhase.Counting);
        Assert.All(control,read=>Assert.False(Powered(read)));
    }

    [Fact]
    public async Task DueDelayClosesContactBeforeSameTickConsumerIntegrationAndSaveResetIsExact()
    {
        const float seconds=.1234567f;
        var construction=Construction(seconds,delayed:true);
        var saved=new WorkshopSavedConstruction(construction,new(7));
        var loaded=WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(saved,loaded);
        var part=Assert.IsType<WorkshopGenericInstance>(loaded.Construction.Instances.Single(row=>row.Id.Value==3));
        Assert.True(F32Bits.Equal(seconds,part.Parameters[new("hold_seconds")]));
        var (built,reads,reset,_)=await WorkshopIntegrationHarness.ObserveReset(loaded.Construction,180);
        var first=reads.First(read=>State(read).Phase==ActivationTimerPhase.Counting);
        var delay=Enumerable.Range(0,first.Timers.Count).Select(i=>first.Timers[i]).Single(row=>row.Node == SignalTestNodes.Only(first.Activations, new(6)));
        Assert.Equal(delay.DueTick,first.Tick.Value);
        Assert.True(Powered(first));
        var before=reads.Single(read=>read.Tick.Value+1==first.Tick.Value);
        Assert.True(Blade(first).Speed>0f, "gate accelerates on the due boundary");
        Assert.True(Travel(first)>Travel(before), "gate blade starts moving on the due boundary");
        var (_,control,_,_)=await WorkshopIntegrationHarness.ObserveReset(Construction(seconds,supply:false,delayed:true),180);
        Assert.True(Travel(first)>Travel(control.Single(read=>read.Tick.Value==first.Tick.Value)), "same timer without supply cannot move the blade");
        Assert.False(Powered(reads.Single(read=>read.Tick.Value==State(first).DueTick)));
        NoFixedCapacityTests.AssertSameState(built,reset,"saved timed contact Reset");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(13f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidDurationDoesNotAlterCanonicalPart(float value)
    {
        var valid=Part();
        Assert.Throws<ArgumentException>(()=>Part(value));
        Assert.Equal(2f,valid.Parameters[new("hold_seconds")]);
    }

    [Fact]
    public void BusyInputsDoNotExtendAndExpiryRearmsWithoutAnyOutput()
    {
        var declaration=new ActivationTimerDeclaration(new(1),12,TimerCompletionPolicy.Rearm,TimerBoundary.BeforeNetworks,TimerElapsedSignal.None);
        var first=new ActivationOccurrence(ActivationOccurrenceKind.Contact,new(2),new(0,0),
            new(new(2),new(3),new(4),new(0,0),new(1f),ActivationCauseKind.Physical));
        var counting=ActivationTimerState.Ready(new(1)).Trigger(declaration,first,4);
        var busy=first with {Time=new(4,0),Cause=first.Cause with {Time=new(4,0)}};
        Assert.Equal(counting,counting.Trigger(declaration,busy,4));
        Assert.Equal(counting,counting.Complete(declaration,new(11),4,out var early));
        Assert.Null(early);
        var ready=counting.Complete(declaration,new(12),4,out var output);
        Assert.Null(output);
        Assert.Equal(ActivationTimerState.Ready(new(1)),ready);
        var atExpiry=first with {Time=new(48,0),Cause=first.Cause with {Time=new(48,0)}};
        var next=ready.Trigger(declaration,atExpiry,4);
        Assert.Equal(12UL,next.StartedTick); Assert.Equal(24UL,next.DueTick);
        Assert.Throws<ArgumentException>(()=>counting.Complete(declaration with {Node=new(99)},new(12),4,out _));
    }

    [Fact]
    public void ScheduledExpiryRetriggerAndPhysicalBypassShareOneChronologicalRouter()
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(5));
        var nodes = new ActivationNodeDeclaration[]
        {
            new(new(1),new(1),ActivationNodeKind.ContactSource,ActivationTestTicks.ContactId(scene, new(1))),
            new(new(2),new(2),ActivationNodeKind.Timer,default,12),
            new(new(3),new(3),ActivationNodeKind.Timer,default,12,Completion:TimerCompletionPolicy.Rearm,Boundary:TimerBoundary.BeforeNetworks,ElapsedSignal:TimerElapsedSignal.None),
            new(new(4),new(4),ActivationNodeKind.StickyFirstInput,default),
            new(new(5),new(5),ActivationNodeKind.ContactSource,ActivationTestTicks.ContactId(scene, new(5))),
            new(new(6),new(6),ActivationNodeKind.StateLatch,default)
        };
        var network = new ActivationNetwork(nodes,
        [
            new(new(1),new(2),PortRole.ActivationIn),new(new(1),new(3),PortRole.ActivationIn),
            new(new(2),new(3),PortRole.ActivationIn),new(new(2),new(4),PortRole.ActivationIn),
            new(new(2),new(6),PortRole.ResetIn),new(new(5),new(3),PortRole.ActivationIn),
            new(new(5),new(4),PortRole.ActivationIn),new(new(5),new(6),PortRole.SetIn)
        ], contacts: [new(new(3), new(3), new(3), SignalContactState.TimerCounting)]);
        var first = ActivationTestTicks.Hit(scene, new(1), 0);
        var initial = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),[first],new(0),[]);
        var scheduled = network.AdvanceScheduled(initial,new(12), scene);
        Assert.Equal(24UL,scheduled.State.Timers[1].DueTick);
        Assert.Equal(ActivationPhase.Clear,scheduled.State.Activations[3].Phase);
        Assert.True(network.ContactClosed(scheduled.State.Activations,scheduled.State.Timers,new(3)));
        Assert.Equal(12UL,initial.Timers[1].DueTick); // candidate did not mutate its source
        var physical = ActivationTestTicks.Hit(scene, new(5), 47);
        var final = network.ConsumeScheduled(scheduled,[physical],new(12),[],[],default,[]);
        Assert.Equal(new ActivationNodeId(5),final.Activations[3].Emitter); // earlier physical bypass wins
        Assert.Equal(ActivationPhase.Clear,final.Activations[5].Phase); // scheduled Reset dominates physical Set
        Assert.Equal(24UL,final.Timers[1].DueTick); // retained due event did not deliver twice
        Assert.Equal(final.Activations[1].Occurrence, final.Timers[1].Input);
        var beforeScheduledStamp = final.Activations[4].Occurrence;
        Assert.True(beforeScheduledStamp.Time < final.Timers[1].Input.Time);
        network.ValidateRead(final, new(12), 4, scene);
        var retry = network.ConsumeScheduled(network.AdvanceScheduled(initial,new(12), scene),[physical],new(12),[],[],default,[]);
        Assert.Equal(final.Timers[1],retry.Timers[1]);
        Assert.Equal(final.Activations[3],retry.Activations[3]);
    }

    [Fact]
    public async Task SupplyLossNeverPausesAndRestorationAfterExpiryNeverReplays()
    {
        var phases=await WorkshopIntegrationHarness.ObservePhases(Construction(2f),
            ([],80),([new(new(4),RunControlValue.Of(ElectricalEnable.Disabled))],40),
            ([new(new(4),RunControlValue.Of(ElectricalEnable.Enabled))],40),([new(new(4),RunControlValue.Of(ElectricalEnable.Disabled))],200),
            ([new(new(4),RunControlValue.Of(ElectricalEnable.Enabled))],20));
        var counting=phases[0].First(read=>State(read).Phase==ActivationTimerPhase.Counting);
        var due=State(counting).DueTick;
        Assert.All(phases[1],read=>Assert.False(Powered(read)));
        Assert.All(phases[1],read=>Assert.Equal(due,State(read).DueTick));
        Assert.Contains(phases[2],Powered);
        var all=phases.SelectMany(reads=>reads).ToArray();
        Assert.Equal(ActivationTimerPhase.Ready,State(all.Single(read=>read.Tick.Value==due)).Phase);
        Assert.All(phases[4],read=>Assert.True(!Powered(read)&&State(read).Phase==ActivationTimerPhase.Ready));
    }

    [Fact]
    public async Task DistinctPhysicalAndDelayedTriggersProduceTwoWindowsWithoutChangingSourceAdmission()
    {
        var construction=Construction(.1f);
        var parts=construction.Instances.Select(instance=>instance.Id.Value==6
            ? (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"),new(6),-3,2,0,0,0,0,1,new([new(new ParameterId("delay_seconds"),.2f)]))
            : instance).ToArray();
        construction=construction with {Instances=new(parts),Connections=construction.Connections.With(Signal(2,6)).With(Signal(6,3))};
        var (_,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,180);
        var windows=reads.Where(read=>State(read).Phase==ActivationTimerPhase.Counting).Select(read=>State(read).StartedTick).Distinct().ToArray();
        Assert.Equal(2,windows.Length); Assert.Equal(windows[0]+24,windows[1]);
        Assert.All(reads.Where(read=>read.Tick.Value>=windows[0]+12&&read.Tick.Value<windows[1]),read=>Assert.False(Powered(read)));
    }


    [Fact]
    public async Task ActualCoordinatorRejectsForgedEarlyRearmBusyRestartAndForeignIdentity()
    {
        var construction=Construction(.2f);
        var (_,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,180);
        var first=reads.First(read=>State(read).Phase==ActivationTimerPhase.Counting);
        var next=reads.Single(read=>read.Tick.Value==first.Tick.Value+1);
        WorkshopRead Replace(WorkshopRead read,ActivationTimerState state) =>
            read with {Timers=new PhysicsTimerRead(Enumerable.Range(0,read.Timers.Count).Select(i=>read.Timers[i].Node==state.Node?state:read.Timers[i]).ToArray())};
        async Task Check(WorkshopRead before, WorkshopRead expected, bool forged)
        {
            await using var device = new CandidateTransport();
            await using var simulation = new WorkshopSimulation(device, new WorkshopPhysicsEngineTests.StepClock(),
                CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)), new(1), new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Construct(CompiledSceneFixture.Compile(construction))).Outcome);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
            while (simulation.Committed.Tick.Value < before.Tick.Value)
                Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
            var committed = simulation.Committed;
            device.Transform = read => read with { Timers = expected.Timers };
            var result = await simulation.Advance();
            Assert.Equal(forged ? WorkshopCommandOutcome.Faulted : WorkshopCommandOutcome.Applied, result.Outcome);
            if (forged)
            {
                Assert.Equal(WorkshopRejection.InvalidRead, result.Reason);
                NoFixedCapacityTests.AssertSameState(committed, simulation.Committed, "forged timer leaves committed state intact");
                device.Transform = null;
                Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Reset()).Outcome);
                Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
                Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
            }
            else Assert.Equal(State(expected), State(simulation.Committed));
        }
        Task Refused(WorkshopRead before, WorkshopRead forged) => Check(before, forged, true);
        await Check(first, next, false);
        var beforeStart=reads.Single(read=>read.Tick.Value+1==first.Tick.Value);
        await Check(beforeStart, first, false);
        var backTime=ActivationTime.Boundary(new(State(first).StartedTick-1),4);
        var backInput=State(first).Input with {Time=backTime,Cause=State(first).Input.Cause with {Time=backTime}};
        await Refused(beforeStart,Replace(first,State(first) with {StartedTick=State(first).StartedTick-1,DueTick=State(first).DueTick-1,Input=backInput}));
        await Refused(beforeStart,Replace(first,State(first) with {Input=backInput}));
        await Refused(first,Replace(next,ActivationTimerState.Ready(State(next).Node)));
        await Refused(first,Replace(next,State(next) with {DueTick=State(next).DueTick+1}));
        await Refused(first,Replace(next,State(next) with {StartedTick=State(next).StartedTick+1,DueTick=State(next).DueTick+1}));
        var foreign=Enumerable.Range(0,next.Timers.Count).Select(i=>next.Timers[i].Node == SignalTestNodes.Only(next.Activations, new(3))?next.Timers[i] with {Node=new(ulong.MaxValue)}:next.Timers[i]).ToArray();
        await Refused(first,next with {Timers=new(foreign.OrderBy(row => row.Node.Value).ToArray())});
        var beforeExpiry=reads.Single(read=>read.Tick.Value+1==State(first).DueTick);
        var expiry=reads.Single(read=>read.Tick.Value==State(first).DueTick);
        await Check(beforeExpiry, expiry, false);
        await Refused(beforeExpiry,Replace(expiry,State(first) with {StartedTick=State(first).DueTick-1,DueTick=State(first).DueTick+23}));
        Assert.Equal(State(first),State(reads.Single(read=>read.Tick.Value==first.Tick.Value)));
    }


    [Fact]
    public async Task ActualDeviceKeepsEarlierPhysicalBypassAheadOfSameBoundaryDelay()
    {
        var original=Construction(.2f,delayed:true);
        var parts=original.Instances.ToArray().Concat(new IWorkshopInstance[]
        {
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(7),12,5.96f,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(8),12,1,0,0,0,0,1),
            PlacedParts.Lamp(new(9),15,2,0,0,0,0,1)
        }).ToArray();
        var baseline=original with {Instances=new(parts),Connections=original.Connections.With(Signal(6,9)).With(Signal(8,9))};
        static ActivationLatch Node(WorkshopRead read,ulong id)=>
            Enumerable.Range(0,read.Activations.Count).Select(i=>read.Activations[i]).Single(row=>row.Owner.Value==id);
        // Unchanged physical geometry determines the two real contact boundaries.
        var (_,observed,_,_)=await WorkshopIntegrationHarness.ObserveReset(baseline,180);
        var first=observed.First(read=>Node(read,2).Phase==ActivationPhase.Latched);
        var second=observed.First(read=>Node(read,8).Phase==ActivationPhase.Latched);
        Assert.True(Node(second,8).EventOrdinal<second.Tick.Value*4, "fixture contact must precede the publication boundary");
        var ticks=second.Tick.Value-first.Tick.Value;
        Assert.InRange(ticks,12UL,1440UL);
        var seconds=(float)ticks/120f;
        Assert.Equal((float)ticks,MathF.Ceiling(seconds*120f));
        parts=parts.Select(part=>part.Id.Value==6
            ? WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"),new(6),-3,2,0,0,0,0,1,
                new([new(new ParameterId("delay_seconds"),seconds)])) : part).ToArray();
        var (_,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(baseline with {Instances=new(parts)},180);
        var due=reads.Single(read=>read.Tick.Value==second.Tick.Value);
        Assert.Equal(due.Tick.Value,Enumerable.Range(0,due.Timers.Count).Select(i=>due.Timers[i]).Single(row=>row.Node == SignalTestNodes.Only(due.Activations, new(6))).DueTick);
        Assert.Equal(ActivationPhase.Clear,Node(reads.Single(read=>read.Tick.Value+1==due.Tick.Value),9).Phase);
        Assert.True(Node(due,9).Emitter == Node(due,8).Node, $"Lamp={Node(due,9)}; physical={Node(due,8)}; boundary={due.Tick.Value}; first={first.Tick.Value}");
        Assert.Equal(ActivationOccurrenceKind.Contact,Node(due,9).Kind);
        Assert.True(Node(due,9).EventOrdinal<due.Tick.Value*4);
    }
    [Fact]
    public void ScheduledStageNeedsNoOrientationReadButPhysicalStageRequiresIt()
    {
        var network=new ActivationNetwork([new(new(1),new(1),ActivationNodeKind.OrientationSource,default,Sensor:new(1))],[]);
        var schedule=network.AdvanceScheduled(new(network.Clear(),network.ClearTimers(),network.ClearMemory()),new(1), ActivationTestTicks.EmptyScene);
        Assert.Equal(ActivationPhase.Clear,schedule.State.Activations[0].Phase);
        var error=Assert.Throws<ArgumentException>(()=>network.ConsumeScheduled(schedule,[],new(1),[],[],default,[]));
        Assert.Equal("Orientation sensor read is missing.",error.Message);
    }

    /// <summary>CAT-033: the declared colliders in order: the body and foot boxes, then the parts that stand proud of the body
    /// (visible = solid): the face panel, the indicator, and the trigger, input and output port sockets.</summary>
    [Fact]
    public void TheHoldTimerDeclaresItsBodyFootAndProudPartsInOrder()
    {
        var colliders = DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("hold_timer"));
        Assert.Equal(7, colliders.Count);
        TestBundle.AssertCollider(colliders[0], CuriousContraptions.Gpu.ColliderShapeKind.Box, 0f, new(.7f, .55f, .325f), new(0f, 0f, 0f));
        TestBundle.AssertCollider(colliders[1], CuriousContraptions.Gpu.ColliderShapeKind.Box, 0f, new(.8f, .07f, .425f), new(0f, -.62f, 0f));
        TestBundle.AssertCollider(colliders[2], CuriousContraptions.Gpu.ColliderShapeKind.Box, 0f, new(.59f, .36f, .0225f), new(0f, 0f, .35f));
        TestBundle.AssertCollider(colliders[3], CuriousContraptions.Gpu.ColliderShapeKind.Sphere, .07f, default, new(0f, -.22f, .4f));
        TestBundle.AssertCollider(colliders[4], CuriousContraptions.Gpu.ColliderShapeKind.Sphere, .08f, default, new(0f, .65f, .2f));
        TestBundle.AssertCollider(colliders[5], CuriousContraptions.Gpu.ColliderShapeKind.Sphere, .08f, default, new(-.78f, 0f, 0f));
        TestBundle.AssertCollider(colliders[6], CuriousContraptions.Gpu.ColliderShapeKind.Sphere, .08f, default, new(.78f, 0f, 0f));
    }

    [Fact]
    public void CompiledHoldGeometryMatchesItsDeclaredHousingFootAndProudParts()
    {
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(2),WorkshopCadenceSettings.Default(),new(Part())),new(101,206));
        // The housing and foot boxes, then the parts that stand proud of the housing (visible = solid): the face panel, the
        // indicator and the three ports.
        var shapes=scene.Colliders.ToArray().Where(row=>row.Body.Value==3).ToArray();
        Assert.Equal(7,shapes.Length);
        Assert.Contains(shapes,row=>row.Shape==CuriousContraptions.Gpu.ColliderShapeKind.Box && row.HalfExtents==new MetreVector(.7f,.55f,.325f) && row.Pose.Translation==new MetreVector(0f,0f,0f));
        Assert.Contains(shapes,row=>row.Shape==CuriousContraptions.Gpu.ColliderShapeKind.Box && row.HalfExtents==new MetreVector(.8f,.07f,.425f) && row.Pose.Translation==new MetreVector(0f,-.62f,0f));
        Assert.Contains(shapes,row=>row.Shape==CuriousContraptions.Gpu.ColliderShapeKind.Box && row.HalfExtents==new MetreVector(.59f,.36f,.0225f) && row.Pose.Translation==new MetreVector(0f,0f,.35f));
        Assert.Contains(shapes,row=>row.Shape==CuriousContraptions.Gpu.ColliderShapeKind.Sphere && row.Radius==new Metres(.07f) && row.Pose.Translation==new MetreVector(0f,-.22f,.4f));
        foreach(var port in new[]{new MetreVector(0f,.65f,.2f),new MetreVector(-.78f,0f,0f),new MetreVector(.78f,0f,0f)})
            Assert.Contains(shapes,row=>row.Shape==CuriousContraptions.Gpu.ColliderShapeKind.Sphere && row.Radius==new Metres(.08f) && row.Pose.Translation==port);
        foreach(var shape in shapes)
        {
            var material=scene.Materials.ToArray().Single(row=>row.Id==shape.Material);
            Assert.Equal(new Restitution(1f),material.Restitution);
            Assert.Equal(new FrictionCoefficient(.3f),material.Friction);
            Assert.Equal(new LinearSpeed(.1f),material.BounceThreshold);
        }
    }

    // The real device produces every candidate; only its outward transport result is forged for admission controls.
    private sealed class CandidateTransport : IWorkshopGpuDevice
    {
        public ValueTask<WorkshopGpuCandidate> ApplyFiniteWork(WorkshopRead committed, CommandSequence sequence, OwnedFiniteWorkRequest request) =>
            _device.ApplyFiniteWork(committed, sequence, request);

        private readonly WorkshopGpuDevice _device = new(new CuriousContraptions.Simulation.BrowserGpuTransport(
            new CuriousContraptions.Abstractions.EventRingPublication()), new(101, 206));
        public Func<WorkshopRead, WorkshopRead>? Transform { get; set; }
        public ValueTask<WorkshopGpuCandidate> Admit(ICompiledScene construction, SimulationEpoch epoch,
            WorkshopGpuProfile profile, CommandSequence sequence) => _device.Admit(construction, epoch, profile, sequence);
        public async ValueTask<WorkshopGpuCandidate> Advance(WorkshopRead source, CommandSequence sequence, WorkshopTickControls controls)
        {
            var candidate = await _device.Advance(source, sequence, controls);
            return Transform is { } transform ? candidate with { Read = transform(candidate.Read) } : candidate;
        }
        public void Commit(CommandSequence sequence) => _device.Commit(sequence);
        public void Discard(CommandSequence sequence) => _device.Discard(sequence);
        public ValueTask DisposeAsync() => _device.DisposeAsync();
    }

    internal sealed class GatedRealTransport : IWorkshopGpuTransport
    {
        private readonly CuriousContraptions.Simulation.BrowserGpuTransport _real=new(new CuriousContraptions.Abstractions.EventRingPublication());
        public TaskCompletionSource? Entered, Release;
        public bool FailRead;
        public Task Initialize()=>_real.Initialize();
        public async Task Stage(ReadOnlyMemory<byte> input,WorkshopGpuOperation operation,PhysicsTickInputs inputs)
        {
            if(Release is { } gate && operation==WorkshopGpuOperation.Advance)
            { Entered!.TrySetResult(); await gate.Task; }
            await _real.Stage(input,operation,inputs);
        }
        public WorkshopTransportCandidate Read()
        {
            if(FailRead) { FailRead=false; throw new InvalidOperationException("Test-owned read refusal."); }
            return _real.Read();
        }
        public void PrepareEvents(byte[] batch)=>_real.PrepareEvents(batch);
        public void PublishEvents()=>_real.PublishEvents();
        public void Commit()=>_real.Commit();
        public void Discard()=>_real.Discard();
        public bool DeviceReady()=>_real.DeviceReady();
        public void Dispose()=>_real.Dispose();
    }

    [Fact]
    public async Task QueuedDiscardedAndFailedDueCandidatesRetainCommittedTimerAndDelivery()
    {
        var transport=new GatedRealTransport();
        await using var device=new WorkshopGpuDevice(transport,new(101,206));
        var construction=Construction(.1f,delayed:true);
        var profile=new WorkshopGpuProfile(SimulationCadence.Hz120,PhysicalStepProfile.Canonical480Hz,new(1));
        ulong sequence=1;
        var candidate=await device.Admit(CompiledSceneFixture.Compile(construction),new(1),profile,new(sequence++));
        var committed=candidate.Read; device.Commit(candidate.Sequence); device.Discard(candidate.Sequence);
        var controls=new WorkshopTickControls([ElectricalEnable.Enabled]);
        ulong due=0;
        for(var tick=0;tick<100;tick++)
        {
            candidate=await device.Advance(committed,new(sequence++),controls);
            committed=candidate.Read; device.Commit(candidate.Sequence); device.Discard(candidate.Sequence);
            var delay=Enumerable.Range(0,committed.Timers.Count).Select(i=>committed.Timers[i]).Single(row=>row.Node == SignalTestNodes.Only(committed.Activations, new(6)));
            if(delay.Phase==ActivationTimerPhase.Counting) due=delay.DueTick;
            if(due!=0&&committed.Tick.Value+1==due) break;
        }
        Assert.NotEqual(0UL,due); Assert.Equal(ActivationTimerPhase.Ready,State(committed).Phase);
        transport.Entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=device.Advance(committed,new(sequence++),controls).AsTask();
        await transport.Entered.Task;
        var queued=device.Advance(committed,new(sequence++),controls).AsTask();
        Assert.False(queued.IsCompleted);
        transport.Release.SetResult();
        var discarded=await first;
        Assert.Equal(ActivationTimerPhase.Counting,State(discarded.Read).Phase);
        Assert.Equal(due,State(discarded.Read).StartedTick);
        device.Discard(discarded.Sequence);
        var retried=await queued;
        Assert.Equal(State(discarded.Read),State(retried.Read));
        device.Discard(retried.Sequence);
        transport.Release=null; transport.FailRead=true;
        await Assert.ThrowsAsync<InvalidOperationException>(async()=>await device.Advance(committed,new(sequence++),controls));
        var recovered=await device.Advance(committed,new(sequence++),controls);
        Assert.Equal(State(discarded.Read),State(recovered.Read));
        Assert.True(Powered(recovered.Read));
        device.Commit(recovered.Sequence); device.Discard(recovered.Sequence);
    }

}

[Collection<NativeSceneCollectionDefinition>]
public sealed class HoldTimerPresentationTests(NativeSceneFixture godot)
{
    private static WorkshopResponse Response(WorkshopRead read, ulong publication) =>
        new(default,WorkshopResponseKind.Read,new(WorkshopCommandOutcome.Applied,WorkshopRejection.None),
            WorkshopSimulationPhase.Running,read,new(101,206),new(publication),new(1),new(1),new(1),new(read.Tick.Value));

    [Fact]
    public async Task ActualCommittedWindowDrivesAnchoredBarAndIndependentLampAndHiddenCatchUp()
    {
        var construction=HoldTimerTests.Construction(.2f,supply:false);
        var (_,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,180);
        var first=reads.First(read=>HoldTimerTests.State(read).Phase==ActivationTimerPhase.Counting);
        var interval = HoldTimerTests.State(first);
        var due = interval.DueTick;
        var duration = due - interval.StartedTick;
        const float widthAllowance = .10f;
        var expired=reads.Single(read=>read.Tick.Value==due);
        var evaluator=new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), CompiledSceneFixture.Compile(construction),Response(first,1));
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var part=registry.Create(HoldTimerTests.Kind); var untouched=registry.Create(HoldTimerTests.Kind);
        try
        {
            godot.Tree.Root.AddChild(part); godot.Tree.Root.AddChild(untouched);
            var bar=part.GetNode<Node3D>("Visual/Remaining");
            var indicator=part.GetNode<MeshInstance3D>("Visual/Indicator");
            var material=Assert.IsType<StandardMaterial3D>(indicator.MaterialOverride);
            ApplySamples(new PhysicalTime(checked(first.Tick.Value * construction.Settings.PhysicalStepsPerCommit)));
            var fullWidth = bar.Scale.X;
            Assert.True(bar.Visible); Assert.Equal(-.5f,bar.Position.X); Assert.Equal(1f,fullWidth);
            Assert.Equal(.5f,bar.GetNode<Node3D>("Bar").Position.X);
            Assert.False(untouched.GetNode<Node3D>("Visual/Remaining").Visible); // no binding delivery: positive state is absent

            var equalIntervalTicks = duration / 3;
            var earlierWidth = ObserveCountingWidth(first.Tick.Value + equalIntervalTicks, 2);
            var midpointWidth = ObserveCountingWidth(interval.StartedTick + duration / 2, 3);
            var laterWidth = ObserveCountingWidth(first.Tick.Value + 2 * equalIntervalTicks, 4);
            Assert.True(laterWidth < midpointWidth && midpointWidth < earlierWidth,
                "The remaining bar must shorten between Counting commits.");

            var firstLoss = fullWidth - earlierWidth;
            var secondLoss = earlierWidth - laterWidth;
            Assert.InRange(secondLoss, firstLoss - widthAllowance, firstLoss + widthAllowance);
            Assert.Equal(new Color("#f7cb52"),material.AlbedoColor);

            var time=first.Capture!.Value.Time.Value/1_000_000_000d+.11;

            var target=WorkshopDeclaredPresentation.Targets(CompiledSceneFixture.Compile(construction)).First(row=>row.Owner.Value==3).Target;
            evaluator.SetVisible(target,AnimationProperty.UniformScale,false);
            evaluator.Accept(Response(expired,5));
            Assert.DoesNotContain(evaluator.Advance(AnimationTestTime.Seconds(time+.2)),sample=>sample.Owner.Value==3);
            evaluator.SetVisible(target,AnimationProperty.UniformScale,true);
            ApplySamples(AnimationTestTime.Seconds(time+.21));
            Assert.False(bar.Visible); Assert.Equal(.001f,bar.Scale.X); Assert.Equal(-.5f,bar.Position.X);
            Assert.Equal(new Color("#556573"),material.AlbedoColor);
            Assert.Throws<ArgumentException>(()=>evaluator.Accept(Response(first,6)));
            Assert.False(bar.Visible); Assert.Equal(new Color("#556573"),material.AlbedoColor);

            float ObserveCountingWidth(ulong tick, ulong publication)
            {
                var counting = reads.Single(read => read.Tick.Value == tick);
                Assert.Equal(ActivationTimerPhase.Counting, HoldTimerTests.State(counting).Phase);
                evaluator.Accept(Response(counting, publication));
                ApplySamples(new PhysicalTime(checked(counting.Tick.Value * construction.Settings.PhysicalStepsPerCommit)));

                var width = bar.Scale.X;
                Assert.True(bar.Visible && width > 0f && width < 1f, "A Counting commit must show a positive bar shorter than full.");
                // CAT-033 maps the accepted interval linearly from 1 to 0.001. On the 1 m bar,
                // allow one bar height (0.10 m) of width error to exclude the visible plateau and nonlinear display.
                var elapsedFraction = (float)(counting.Tick.Value - interval.StartedTick) / duration;
                var expectedWidth = (1f - elapsedFraction) + .001f * elapsedFraction;
                Assert.InRange(width, expectedWidth - widthAllowance, expectedWidth + widthAllowance);
                return width;
            }

            void ApplySamples(PhysicalTime sampleTime)
            {
                foreach (var sample in evaluator.Advance(sampleTime))
                    if (sample.Owner.Value == 3)
                        part.ApplyDeclaredProperty(sample.Binding, sample.Value);
            }
        }
        finally { part.Free(); untouched.Free(); }
    }
}
