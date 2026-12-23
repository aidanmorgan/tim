using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class ActivationTimerTests
{
    private static (IActivationProgram Network, IPhysicsSceneDeclaration Scene, ContactTriggerRead First, ContactTriggerRead Second) Fixture(bool bypass = false)
    {
        var instances = new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1),0,4,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2),0,2,0,0,0,0,1),
            PlacedParts.Lamp(new(3),3,1,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(4), 2, 2, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(5),0,1,0,0,0,0,1));
        var links = new WorkshopConnections(Link(2,4),Link(5,4),Link(4,3));
        if (bypass) links = links.With(Link(5,3));
        var construction = new WorkshopConstruction(new(1),WorkshopCadenceSettings.Default(),instances,Connections:links);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction,new(1,2));
        ContactTriggerRead Event(ulong owner,uint ordinal) => new(instances.Identities[new(owner)].Signals[new("signal")].Trigger,
            new(owner),new(1),1,scene.Colliders.ToArray().First(c=>c.Body.Value==owner).Id,ordinal,0f,new(1f));
        return (WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction),scene,Event(2,10),Event(5,20));
    }
    private static WorkshopConnection Link(ulong a,ulong b) => new(new(a),new PortId("ActivationOut"),new(b),new PortId("ActivationIn"),WorkshopConnectionDomain.Activation);
    private static ActivationLatch Node(PhysicsActivationRead read,ulong id)
    {
        for(var i=0;i<read.Count;i++) if(read[i].Owner.Value==id)return read[i];
        throw new InvalidOperationException();
    }
    // Story 9A.22: a due timer completes in the scheduled stage, whose checkpoint carries no transitions; the Physical stage replays the
    // deferred occurrence and emits it exactly once (the event producer reads only the Physical stage's transitions).
    [Fact]
    public void TheScheduledStageEmitsNothingAndThePhysicalStageEmitsTheDueTimerOnce()
    {
        var (network,scene,first,_) = Fixture();
        var counting = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        var started = Assert.Single(Enumerable.Range(0,counting.Transitions.Count).Select(i=>counting.Transitions[i]));
        Assert.Equal((ActivationTransitionKind.Emitted,SignalTestNodes.Only(network, new(2)),ActivationOccurrenceKind.Contact),(started.Kind,started.Node,started.Occurrence.Kind));
        var before = ActivationTestTicks.Advance(network, scene, counting,[],new(122),[]);
        Assert.Equal(0,before.Transitions.Count);
        var scheduled = network.AdvanceScheduled(before,new(123), scene);
        Assert.Equal(ActivationTimerPhase.Finished,scheduled.State.Timers[0].Phase);
        Assert.Equal(0,scheduled.State.Transitions.Count);
        var due = network.ConsumeScheduled(scheduled,[],new(123),[],[],default,[],[]);
        var emitted = Assert.Single(Enumerable.Range(0,due.Transitions.Count).Select(i=>due.Transitions[i]));
        Assert.Equal((ActivationTransitionKind.Emitted,SignalTestNodes.Only(network, new(4)),ActivationOccurrenceKind.TimerElapsed,0u),
            (emitted.Kind,emitted.Node,emitted.Occurrence.Kind,emitted.Count));
    }

    [Fact]
    public void FractionalStartCeilingAndExactDeadlineEmitDistinctTimerOccurrence()
    {
        var (network,scene,first,_) = Fixture();
        var clear = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var counting = ActivationTestTicks.Advance(network, scene, clear,new[]{first},new(3),[]);
        Assert.Equal(ActivationTimerPhase.Ready,clear.Timers[0].Phase);
        Assert.Equal(ActivationTimerPhase.Counting,counting.Timers[0].Phase);
        Assert.Equal(3UL,counting.Timers[0].StartedTick); Assert.Equal(123UL,counting.Timers[0].DueTick);
        var before = ActivationTestTicks.Advance(network, scene, counting,[],new(122),[]);
        Assert.Equal(ActivationPhase.Clear,Node(before.Activations,3).Phase);
        var due = ActivationTestTicks.Advance(network, scene, before,[],new(123),[]);
        var lamp = Node(due.Activations,3);
        Assert.Equal(ActivationTimerPhase.Finished,due.Timers[0].Phase);
        Assert.Equal(ActivationOccurrenceKind.TimerElapsed,lamp.Kind);
        Assert.Equal(SignalTestNodes.Only(network, new(4)),lamp.Emitter);
        Assert.Equal(492u,lamp.EventOrdinal); Assert.Equal(0f,lamp.EventPhase);
        Assert.Equal(first.EventOrdinal,lamp.CauseOrdinal); Assert.Equal(first.Id.Value,lamp.Source.Value);
        network.ValidateRead(due,new(123),4,scene);
        Assert.Throws<ArgumentException>(()=>network.ValidateRead(due,new(122),4,scene));
        Assert.Equal(ActivationTimerPhase.Ready,network.ClearTimers()[0].Phase);
    }
    [Fact]
    public void BusyAndFinishedInputsDoNotRestartOrReemit()
    {
        var (network,scene,first,second) = Fixture();
        var counting = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        var busy = ActivationTestTicks.Advance(network, scene, counting,new[]{second},new(5),[]);
        Assert.Equal(counting.Timers[0],busy.Timers[0]);
        var finished = ActivationTestTicks.Advance(network, scene, busy,[],new(123),[]);
        var fresh = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        var freshFinished = ActivationTestTicks.Advance(network, scene, fresh,[],new(123),[]);
        // The busy input did not restart the interval: it finishes exactly as an undisturbed one does.
        Assert.Equal(ActivationTimerPhase.Finished,finished.Timers[0].Phase);
        Assert.Equal(freshFinished.Timers[0],finished.Timers[0]);
        var ignored = ActivationTestTicks.Advance(network, scene, freshFinished,
            new[]{second with {EventOrdinal=500}},new(125),[]);
        Assert.Equal(ActivationPhase.Latched,Node(ignored.Activations,5).Phase);
        Assert.Equal(freshFinished.Timers[0],ignored.Timers[0]);
        Assert.Equal(Node(freshFinished.Activations,3),Node(ignored.Activations,3));
    }
    [Fact]
    public void EarlierPhysicalBypassWinsOverDueAtSamePublicationBoundary()
    {
        var (network,scene,first,second) = Fixture(true);
        var counting = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        var due = ActivationTestTicks.Advance(network, scene, counting,
            new[]{second with {EventOrdinal=491}},new(123),[]);
        Assert.Equal(ActivationOccurrenceKind.Contact,Node(due.Activations,3).Kind);
        Assert.Equal(SignalTestNodes.Only(network, new(5)),Node(due.Activations,3).Emitter);
        Assert.Equal(ActivationTimerPhase.Finished,due.Timers[0].Phase);
        network.ValidateRead(due,new(123),4,scene);
    }
    [Fact]
    public void SignedPhaseCeilingExactAndOverflowBoundaries()
    {
        foreach(var substeps in new uint[]{2,4,8})
        {
            var boundary=10*substeps;
            Assert.Equal(10UL,new ActivationTime(boundary,-2048f).CeilingTick(substeps));
            Assert.Equal(10UL,new ActivationTime(boundary,0f).CeilingTick(substeps));
            Assert.Equal(11UL,new ActivationTime(boundary,.25f).CeilingTick(substeps));
            Assert.Equal(10UL,new ActivationTime(boundary-1,2047f).CeilingTick(substeps));
        }
        Assert.Throws<ArgumentException>(()=>new ActivationTime(0,-1f).CeilingTick(4));
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 2048f, MathF.BitDecrement(-2048f) })
            Assert.Throws<ArgumentException>(() => new ActivationTime(1, invalid).Validate());
        var cause=new ActivationCause(new(1),new(1),new(1),new(uint.MaxValue,0f),new(1f), ActivationCauseKind.Physical);
        var input=new ActivationOccurrence(ActivationOccurrenceKind.Contact,new(1),cause.Time,cause);
        Assert.Throws<OverflowException>(()=>ActivationTimerState.Ready(new(2)).Trigger(new(new(2),1440),input,4));
        Assert.Throws<ArgumentException>(() => (input with {Kind=ActivationOccurrenceKind.TimerElapsed,Time=new(uint.MaxValue,.25f)}).Validate());
    }
    [Fact]
    public void AuthoredDeadlineMustFitThePhysicalOrdinalDomain()
    {
        var (network, scene, first, _) = Fixture();
        var timer = Assert.Single(network.Nodes.ToArray(), node => node.Kind == ActivationNodeKind.Timer);
        var last = new SimulationTick(uint.MaxValue / network.Substeps);
        var start = new SimulationTick(last.Value - timer.DurationTicks);
        var clear = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        ActivationCheckpoint Press(SimulationTick tick) => ActivationTestTicks.Advance(network, scene,
            clear, [first with { EventOrdinal = ActivationTime.Boundary(tick, network.Substeps).Ordinal }], tick, []);

        var valid = Press(start);
        Assert.Equal(last.Value, valid.Timers[0].DueTick);
        network.ValidateRead(valid, start, network.Substeps, scene);
        var unrepresentable = new SimulationTick(start.Value + 1);
        Assert.Throws<OverflowException>(() => Press(unrepresentable));

        var old = valid.Timers[0].Input;
        var time = ActivationTime.Boundary(unrepresentable, network.Substeps);
        var input = old with { Time = time, Cause = old.Cause with { Time = time } };
        var rows = Enumerable.Range(0, valid.Activations.Count).Select(i => valid.Activations[i])
            .Select(row => row.Emitter == old.Emitter ? row with { EventOrdinal = time.Ordinal, CauseOrdinal = time.Ordinal } : row);
        var forged = valid with
        {
            Activations = new(rows.ToArray()),
            Timers = new([valid.Timers[0] with { StartedTick = unrepresentable.Value, DueTick = last.Value + 1, Input = input }])
        };
        Assert.Equal("Timer read differs from its declaration, input or deadline.", Assert.Throws<ArgumentException>(() =>
            network.ValidateRead(forged, unrepresentable, network.Substeps, scene)).Message);
        var scheduled = network.AdvanceScheduled(valid, last, scene);
        var elapsed = Assert.Single(scheduled.Deferred.ToArray());
        Assert.Equal(ActivationTime.Boundary(last, network.Substeps), elapsed.Time);
        var settled = network.ConsumeScheduled(scheduled, [], last, [], [], default, [], []);
        network.ValidateRead(settled, last, network.Substeps, scene);
    }

    [Fact]
    public void CompleteWorkerResponseRoundTripsCountingAndFinishedTimerSections()
    {
        var (network,scene,first,_) = Fixture();
        var counting=ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        const float phase = 1.000123f;
        Assert.True(TestPrecision.NeedsMoreThanElevenSignificantBits(phase));
        var timer = counting.Timers[0];
        var input = timer.Input with { Time = timer.Input.Time with { Phase = phase },
            Cause = timer.Input.Cause with { Time = timer.Input.Cause.Time with { Phase = phase } } };
        var activations = Enumerable.Range(0, counting.Activations.Count).Select(i => counting.Activations[i])
            .Select(value => value.Phase == ActivationPhase.Latched ? value with { EventPhase = phase, CausePhase = phase } : value).ToArray();
        counting = counting with { Activations = new(activations), Timers = new([timer with { Input = input }]) };
        var finished=ActivationTestTicks.Advance(network, scene, counting,[],new(123),[]);
        foreach(var withContact in new[]{false,true})
        foreach(var (logical,tick) in new[]{(counting,3UL),(finished,123UL)})
        {
            var body=new CanonicalBody(new(1),1,tick,default,default,default);
            var bytes=new byte[PhysicsMotionRead.ByteLength(1)]; var p=PhysicsMotionRead.HeaderBytes;
            void U(int offset,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset),value);
            U(0,4);U(4,4);U(8,checked((uint)(tick-1)*4));U(12,checked((uint)tick*4));
            for (uint step=0;step<4;step++)
            {
                var offset=p+checked((int)step)*PhysicsMotionRead.PieceBytes;
                U(offset+PhysicsMotionRead.StartOrdinalOffset,checked((uint)(tick-1)*4+step));
                U(offset+PhysicsMotionRead.EndOrdinalOffset,checked((uint)(tick-1)*4+step+1));
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset+PhysicsMotionRead.RotationOffset+PhysicsGpuAbi.RotationWOffset),1f);
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset+PhysicsMotionRead.OwnerOffset),1);
            }
            var bodies=new PhysicsBodyReadSet(new[] {new PhysicsBodyRead(body,CanonicalRotation.Identity,default,default,BodySleepPhase.Awake)});
            var read=new WorkshopRead(new(1),new(tick), new(tick),bodies,new(2),
                new(WorkshopClockDomain.SimulationMonotonic,new(1),new(100000000),new(100000)),
                Motion:PhysicsMotionRead.Decode(bytes,bodies,new(tick)),
                Activations:logical.Activations,Timers:logical.Timers,
                ContactWorks:withContact ? new(new[]{new ContactWorkRead(new(99),new(8),1,new(20))}) : default);
            var response=new WorkshopResponse(default,WorkshopResponseKind.Read,new(WorkshopCommandOutcome.Applied,WorkshopRejection.None),
                WorkshopSimulationPhase.Running,read,new(1,2),new(1),new(1),new(1),new(1),new(tick));
            var encoded=WorkshopWireFlatBuffers.EncodeResponse(response);
            var decoded=WorkshopWireFlatBuffers.DecodeResponse(encoded);
            Assert.True(read.HasSameContent(decoded.Read));
            Assert.Equal(withContact ? 1 : 0, decoded.Read.ContactWorks.Count);
            Assert.Equal(logical.Timers[0],decoded.Read.Timers[0]);
            Assert.True(F32Bits.Equal(phase, decoded.Read.Timers[0].Input.Time.Phase));
            Assert.True(F32Bits.Equal(phase, decoded.Read.Timers[0].Input.Cause.Time.Phase));
            Assert.True(F32Bits.Equal(phase, Node(decoded.Read.Activations, 2).EventPhase));
            Assert.True(F32Bits.Equal(phase, Node(decoded.Read.Activations, 2).CausePhase));
            Assert.Equal(Node(logical.Activations,3),Node(decoded.Read.Activations,3));
        }
    }
    [Fact]
    public void MalformedTimerReadRejectsWithoutChangingCommittedState()
    {
        var (network,scene,first,_) = Fixture();
        var counting=ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),new[]{first},new(3),[]);
        var value=counting.Timers[0];
        foreach(var invalid in new[]{value with {DueTick=122},value with {StartedTick=2},
            value with {Phase=ActivationTimerPhase.Finished},value with {Node=new(99)}})
            Assert.Throws<ArgumentException>(()=>network.ValidateRead(counting with { Timers = new([invalid]) },new(3),4,scene));
        Assert.Throws<ArgumentException>(()=>ActivationTestTicks.Advance(network, scene, counting,new[]{first,first},new(4),[]));
        Assert.Equal(value,counting.Timers[0]);
    }
}
