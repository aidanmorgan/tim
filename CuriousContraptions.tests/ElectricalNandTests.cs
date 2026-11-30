using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Electrical;
using Godot;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>CAT-024 through the real compiler, worker device and Powered Gate motion: supplied output unless both conditions
/// hold, energy only from the bottom supply, settled evaluation order and refused nonmonotone feedback.</summary>
public sealed class ElectricalNandTests
{
    internal static readonly PartId Kind=new("electrical_nand");
    private const ulong Supply=7, Gate=8, Consumer=9;
    private static readonly bool[] NandTruth=[true,true,true,false]; // rows 00, 01, 10, 11 (CAT-024 D1)
    private static WorkshopConnection Link(ulong source,ulong target,PortId input=default)=>BothGateTests.Link(source,target,input == default ? PortId.PowerIn : input);
    private static WorkshopGenericInstance Battery(ulong id,float x,bool enabled)=>PlacedParts.Battery(new(id), (float)(x), 3, 0, enabled: enabled?ElectricalEnable.Enabled:ElectricalEnable.Disabled);
    private static ElectricalLogicRead Logic(WorkshopRead read,ulong owner=Gate)=>BothGateTests.Logic(read,owner);
    private static bool Powered(WorkshopRead read)=>read.Presentation.Actuators.ToArray().Single(row=>row.Owner.Value==Consumer).SupplyClosed;
    private static float BladeY(WorkshopRead read) =>
        3f + read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Consumer).Coordinate;

    /// <summary>Two "power switches" (Battery → ImpactSwitch, Story 9.5b) are the conditions; a ball dropped on a switch closes it
    /// for good. Battery 7 is the separate bottom supply, gate 8 the Not both gate, Powered Gate 9 the consumer.</summary>
    internal static WorkshopConstruction SwitchMachine(ElectricalInputState closed,bool supplyEnabled,bool gateFirst=false,bool reverseLinks=false)
    {
        var parts=new List<IWorkshopInstance>{
            Battery(1,-16,true),Battery(2,-10,true),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"),new(3),-13,1,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"),new(4),-7,1,0,0,0,0,1)};
        if((closed & ElectricalInputState.FirstOnly)!=0) parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(5),-13,3,0,0,0,0,1));
        if((closed & ElectricalInputState.SecondOnly)!=0) parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(6),-7,3,0,0,0,0,1));
        parts.Add(Battery(Supply,-2,supplyEnabled));
        var gate=WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(Gate),3,3,0,0,0,0,1);
        if(gateFirst) parts.Insert(0,gate); else parts.Add(gate);
        parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(Consumer),9,3,0,0,0,0,1));
        var links=new[]{Link(1,3),Link(2,4),Link(3,Gate,PortId.FirstIn),Link(4,Gate,PortId.SecondIn),Link(Supply,Gate),Link(Gate,Consumer)};
        if(reverseLinks) Array.Reverse(links);
        return new(new(2),WorkshopCadenceSettings.Default(),new(parts.ToArray()),Connections:new(links));
    }

    private static Task<List<List<WorkshopRead>>> LatchThenSupply(WorkshopConstruction construction,bool supply)=>
        WorkshopIntegrationHarness.ObservePhases(construction,([],120),
            ([new(new(Supply),RunControlValue.Of(supply?ElectricalEnable.Enabled:ElectricalEnable.Disabled))],90));

    [Theory]
    [InlineData(ElectricalInputState.Neither,true,true)]
    [InlineData(ElectricalInputState.SecondOnly,true,true)]
    [InlineData(ElectricalInputState.FirstOnly,true,true)]
    [InlineData(ElectricalInputState.Both,true,false)]
    [InlineData(ElectricalInputState.Neither,false,false)]
    [InlineData(ElectricalInputState.SecondOnly,false,false)]
    [InlineData(ElectricalInputState.FirstOnly,false,false)]
    [InlineData(ElectricalInputState.Both,false,false)]
    public async Task SwitchedConditionsAndSeparateSupplyDriveTheActualConsumer(ElectricalInputState closed,bool supply,bool expected)
    {
        var phases=await LatchThenSupply(SwitchMachine(closed,supplyEnabled:false),supply);
        var rest=phases[0][^1];
        Assert.All(phases[0],read=>{Assert.False(Logic(read).Supplied);Assert.False(Logic(read).Active);Assert.False(Powered(read));});
        Assert.Equal(closed,Logic(rest).Inputs); // both switches settled before the supply is offered
        Assert.All(phases[1],read=>
        {
            Assert.Equal(closed,Logic(read).Inputs);Assert.Equal(supply,Logic(read).Supplied);
            Assert.Equal(expected,Logic(read).Active);Assert.Equal(expected,Powered(read));
        });
        if(expected) Assert.True(BladeY(phases[1][^1])>BladeY(rest)+.2f);
        else Assert.True(MathF.Abs(BladeY(phases[1][^1])-BladeY(rest))<.01f);
    }

    [Fact]
    public async Task TrueRowWithoutSupplyWireNeverCreatesPower()
    {
        var construction=SwitchMachine(ElectricalInputState.Neither,supplyEnabled:true);
        construction=construction with {Connections=construction.Connections.Without(Link(Supply,Gate))};
        var (built,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,150);
        Assert.All(reads,read=>{Assert.Equal(ElectricalInputState.Neither,Logic(read).Inputs);Assert.False(Logic(read).Supplied);
            Assert.False(Logic(read).Active);Assert.False(Powered(read));});
        Assert.True(MathF.Abs(BladeY(reads[^1])-BladeY(built))<.01f);
    }

    [Fact]
    public async Task ClosingBothSwitchesRetractsTheOutputAndSaveLoadAndResetAreExact()
    {
        var construction=SwitchMachine(ElectricalInputState.Both,supplyEnabled:true);
        var saved=new WorkshopSavedConstruction(construction,new(10));
        var bytes=WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);var loaded=WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);
        Assert.Equal(saved,loaded);
        Assert.Equal(construction.Connections,loaded.Construction.Connections);
        var (built,reads,reset,_)=await WorkshopIntegrationHarness.ObserveReset(loaded.Construction,240);
        Assert.Equal(ElectricalInputState.Neither, Logic(built).Inputs);
        Assert.False(Logic(built).Supplied);
        Assert.False(Logic(built).Active);
        Assert.All(reads,read=>
        {
            var open=Logic(read).Inputs!=ElectricalInputState.Both;
            Assert.True(Logic(read).Supplied);Assert.Equal(open,Logic(read).Active);Assert.Equal(open,Powered(read));
        });
        var closedAt=reads.FindIndex(read=>Logic(read).Inputs==ElectricalInputState.Both);
        Assert.InRange(closedAt,1,reads.Count-60);
        Assert.True(BladeY(reads[closedAt-1])>BladeY(built)+.02f); // the 00 row really opened the consumer first
        Assert.All(reads.Skip(closedAt),read=>Assert.Equal(ElectricalInputState.Both,Logic(read).Inputs));
        Assert.True(BladeY(reads[^1])<BladeY(reads[closedAt-1])-.02f); // and losing the output really closes it again
        NoFixedCapacityTests.AssertSameState(built,reset,"Not both gate Reset");
        Assert.Equal(built.Presentation.Actuators.ToArray(), reset.Presentation.Actuators.ToArray());
        Assert.Equal(built.Presentation.Loads.ToArray(), reset.Presentation.Loads.ToArray());
        Assert.Equal(built.Presentation.Logic.ToArray(), reset.Presentation.Logic.ToArray());
        var (_,replay,_,_)=await WorkshopIntegrationHarness.ObserveReset(loaded.Construction,240);
        Assert.Equal(ElectricalInputState.Neither, Logic(built).Inputs);
        Assert.False(Logic(built).Supplied);
        Assert.False(Logic(built).Active);
        Assert.All(replay,read=>
        {
            var open=Logic(read).Inputs!=ElectricalInputState.Both;
            Assert.True(Logic(read).Supplied);Assert.Equal(open,Logic(read).Active);Assert.Equal(open,Powered(read));
        });
        var replayClosedAt=replay.FindIndex(read=>Logic(read).Inputs==ElectricalInputState.Both);
        Assert.InRange(replayClosedAt,1,replay.Count-60);
        Assert.True(BladeY(replay[replayClosedAt-1])>BladeY(built)+.02f); // the 00 row really opened the consumer first
        Assert.All(replay.Skip(replayClosedAt),read=>Assert.Equal(ElectricalInputState.Both,Logic(read).Inputs));
        Assert.True(BladeY(replay[^1])<BladeY(replay[replayClosedAt-1])-.02f); // and losing the output really closes it again
    }

    /// <summary>The gate placed before its switch-fed inputs used to latch on in a slot-ordered sweep; placement and wiring order
    /// must not change any committed result.</summary>
    [Fact]
    public async Task PlacementAndWiringOrderPreserveTruthTableAndConsumerResponse()
    {
        var variants=new[]{(false,false),(true,false),(false,true),(true,true)};
        foreach(var (gateFirst,reverse) in variants)
        {
            var phases=await LatchThenSupply(SwitchMachine(ElectricalInputState.Both,false,gateFirst,reverse),true);
            Assert.All(phases[1],read=>Assert.InRange(MathF.Abs(BladeY(read)-BladeY(phases[0][^1])),0,.01f));
            Assert.All(phases[1],read=>{Assert.Equal(ElectricalInputState.Both,Logic(read).Inputs);Assert.False(Logic(read).Active);Assert.False(Powered(read));});
        }
    }

    /// <summary>CAT-024 D6 (CAT-026 O9): battery 1 feeds the Not both gate's first input directly and its second input through an
    /// Either gate (its first input only). Enabling it retracts the output on the very first tick.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReconvergentConditionRetractsOutputOnTheSameTick(bool gateFirst)
    {
        ulong either=gateFirst?Gate:6, nand=gateFirst?6:Gate;
        var parts=new List<IWorkshopInstance>{Battery(1,-8,false),Battery(2,-5,true),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind,new(either),-1,3,-3,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(nand),3,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(Consumer),9,3,0,0,0,0,1)};
        if(gateFirst) parts.Reverse();
        var construction=new WorkshopConstruction(new(2),WorkshopCadenceSettings.Default(),new(parts.ToArray()),Connections:new(
            Link(1,nand,PortId.FirstIn),Link(1,either,PortId.FirstIn),Link(2,either),
            Link(either,nand,PortId.SecondIn),Link(2,nand),Link(nand,Consumer)));
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,([],90),([new(new(1),RunControlValue.Of(ElectricalEnable.Enabled))],40));
        Assert.All(phases[0],read=>{Assert.Equal(ElectricalInputState.Neither,Logic(read,nand).Inputs);Assert.True(Logic(read,nand).Active);Assert.True(Powered(read));});
        Assert.True(BladeY(phases[0][^1])>BladeY(phases[0][0])+.2f);
        Assert.All(phases[1],read=>
        {
            Assert.Equal(ElectricalInputState.FirstOnly,Logic(read,either).Inputs);Assert.True(Logic(read,either).Active);
            Assert.Equal(ElectricalInputState.Both,Logic(read,nand).Inputs);Assert.False(Logic(read,nand).Active);Assert.False(Powered(read));
        });
        Assert.True(BladeY(phases[1][^1])<BladeY(phases[0][^1])-.02f);
    }

    /// <summary>A source-free loop of monotone Both Gates is admitted and stays unpowered; the Not both gate it feeds settles after
    /// it, so its true 00 row passes the separate supply.</summary>
    [Fact]
    public async Task MonotoneLoopIsAdmittedStaysUnpoweredAndSettlesBeforeTheGateItFeeds()
    {
        var construction=new WorkshopConstruction(new(2),WorkshopCadenceSettings.Default(),new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(Gate),3,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, BothGateTests.Kind,new(4),-3,3,-3,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, BothGateTests.Kind,new(6),-6,3,-3,0,0,0,1),
            Battery(Supply,-2,true),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(Consumer),9,3,0,0,0,0,1)),
            Connections:new(Link(4,6,PortId.FirstIn),Link(4,6,PortId.SecondIn),Link(4,6),
                Link(6,4,PortId.FirstIn),Link(6,4,PortId.SecondIn),Link(6,4),
                Link(4,Gate,PortId.FirstIn),Link(6,Gate,PortId.SecondIn),Link(Supply,Gate),Link(Gate,Consumer)));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var (built,reads,reset,_)=await WorkshopIntegrationHarness.ObserveReset(construction,60);
        Assert.All(reads,read=>
        {
            Assert.False(Logic(read,4).Active);Assert.False(Logic(read,6).Active);
            Assert.Equal(ElectricalInputState.Neither,Logic(read).Inputs);Assert.True(Logic(read).Active);Assert.True(Powered(read));
        });
        NoFixedCapacityTests.AssertSameState(built,reset,"monotone loop Reset");
    }

    public enum FeedbackLoop { NandToNand, ThroughBothGate, ThroughOr, ThroughOpenSwitch, EnteringPowerIn }
    /// <summary>Each loop as an acyclic construction plus the one wire that closes it, and the ids the refusal must name.</summary>
    internal static (WorkshopConstruction Open, WorkshopConnection Closing, string Ids) LoopCase(FeedbackLoop loop)
    {
        IWorkshopInstance Nand(ulong id,float x)=>WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(id),(float)(x),3,0,0,0,0,1);
        IWorkshopInstance Both(ulong id,float x)=>WorkshopInput.Generic(RuntimeTestServices.Bundle, BothGateTests.Kind,new(id),(float)(x),3,-3,0,0,0,1);
        IWorkshopInstance Either(ulong id,float x)=>WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind,new(id),(float)(x),3,-3,0,0,0,1);
        var supply=Battery(1,-8,true);
        var (parts,links,closing,ids)=loop switch
        {
            FeedbackLoop.NandToNand => (new[]{supply,Nand(4,0),Nand(6,4)},new[]{Link(1,4),Link(1,6),Link(4,6,PortId.FirstIn)},
                Link(6,4,PortId.FirstIn),"4, 6"),
            FeedbackLoop.ThroughBothGate => (new[]{supply,Nand(4,0),Both(6,4)},new[]{Link(1,4),Link(1,6),Link(4,6,PortId.FirstIn),Link(4,6,PortId.SecondIn)},
                Link(6,4,PortId.SecondIn),"4, 6"),
            FeedbackLoop.ThroughOr => (new[]{supply,Nand(4,0),Either(6,4)},new[]{Link(1,4),Link(1,6),Link(4,6,PortId.FirstIn)},
                Link(6,4,PortId.SecondIn),"4, 6"),
            FeedbackLoop.ThroughOpenSwitch => (new[]{supply,Nand(4,0),WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"),new(6),4,1,0,0,0,0,1)},
                new[]{Link(1,4),Link(4,6)},Link(6,4,PortId.FirstIn),"4, 6"),
            FeedbackLoop.EnteringPowerIn => (new[]{supply,Nand(4,0),Both(6,4),Both(7,8)},
                new[]{Link(1,6),Link(1,7),Link(4,7,PortId.FirstIn),Link(7,6,PortId.FirstIn)},
                Link(6,4),"4, 6, 7"),
            _ => throw new ArgumentOutOfRangeException(nameof(loop))
        };
        return (new(new(2),WorkshopCadenceSettings.Default(),new(parts),Connections:new(links)),closing,ids);
    }

    [Theory]
    [InlineData(FeedbackLoop.NandToNand)]
    [InlineData(FeedbackLoop.ThroughBothGate)]
    [InlineData(FeedbackLoop.ThroughOr)]
    [InlineData(FeedbackLoop.ThroughOpenSwitch)]
    [InlineData(FeedbackLoop.EnteringPowerIn)]
    public async Task ZeroDelayFeedbackThroughTheGateIsRefusedAtomicallyBeforeAnySolve(FeedbackLoop loop)
    {
        var (open,closing,ids)=LoopCase(loop);
        open.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle); // the control: the same parts without the closing wire are admitted
        var looped=open with {Connections=open.Connections.With(closing)};
        var refusal=EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback,() => looped.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        Assert.Contains("parts "+ids+".",refusal.Message,StringComparison.Ordinal);
        Assert.InRange(refusal.Message.Length,1,StatusLineBudget);
        // Wire order does not change the refusal.
        EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback,()=>(open with {Connections=new(looped.Connections.Reverse().ToArray())}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        // A stored save holding the loop is refused before any instance is constructed.
        var saveRefusal=SaveFixture.Refused(WorkshopSaveRejection.InvalidConnection,()=>WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,SaveFixture.Forged(looped,10)));
        Assert.Equal(WorkshopEditRejection.NonmonotoneFeedback,Assert.IsType<WorkshopEditRejectedException>(saveRefusal.InnerException).Reason);
        Assert.Equal(open,WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,SaveFixture.Forged(open,10)).Construction); // control
        // The simulation refuses the candidate and keeps its construction.
        await using var device=new WorkshopGpuDevice(new CuriousContraptions.Simulation.BrowserGpuTransport(new CuriousContraptions.Abstractions.EventRingPublication()),new(101,206));
        await using var simulation=new WorkshopSimulation(device,new WorkshopPhysicsEngineTests.StepClock(),CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)),
            new(1),new WorkshopPhysicsEngineTests.NoInstallation(),GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied,(await simulation.Initialize()).Outcome);
        var before=simulation.Scene;
        EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback, () => CompiledSceneFixture.Compile(looped));
        Assert.Equal(before,simulation.Scene);
        Assert.Equal(WorkshopCommandOutcome.Applied,(await simulation.Construct(CompiledSceneFixture.Compile(open))).Outcome);
    }

    /// <summary>The refusal fits the status line however long the loop: the first four ids, ascending, then a count.</summary>
    [Theory]
    [InlineData(3,"4, 10, 11, 12.")]
    [InlineData(4,"4, 10, 11, 12 and 1 more.")]
    [InlineData(40,"4, 10, 11, 12 and 37 more.")]
    public void LongLoopRefusalNamesTheFirstPartsAndCountsTheRest(int bothGates,string named)
    {
        var parts=new List<IWorkshopInstance>{Battery(1,-8,true),WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(4),0,3,0,0,0,0,1)};
        var links=new List<WorkshopConnection>{Link(1,4),Link(4,10,PortId.FirstIn),Link(9+(ulong)bothGates,4,PortId.FirstIn)};
        for(var i=0;i<bothGates;i++)
        {
            var id=10+(ulong)i;
            parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, BothGateTests.Kind,new(id),(float)(-12+3*(i%8)),3,(float)(-3-2*(i/8)),0,0,0,1)); // within the bench range
            links.Add(Link(1,id));
            if(i>0) links.Add(Link(id-1,id,PortId.FirstIn));
        }
        var looped=new WorkshopConstruction(new(2),WorkshopCadenceSettings.Default(),new(parts.ToArray()),Connections:new(links.ToArray()));
        var refusal=EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback,() => looped.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        Assert.Equal("Break the wire loop through parts "+named+" This gate's output cannot feed its own inputs.",refusal.Message);
        Assert.InRange(refusal.Message.Length,1,StatusLineBudget);
    }
    /// <summary>The bottom status line is a 480 px, 12 px-font, word-wrapped label two lines high (Workshop.MakeInterface,
    /// Paragraph(…, 12, …, new(480, 28))): about 70 characters a line, so 120 characters keep a refusal within two lines.</summary>
    private const int StatusLineBudget = 120;

    [Fact]
    public void CompiledGraphRejectsNonmonotoneCycleAsAnInvariant()
    {
        var (open,closing,_)=LoopCase(FeedbackLoop.ThroughBothGate);
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, open,new(1,2));
        var edges=WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, open,DeclaredPhysics.Of).Edges;
        _=new CompiledSupplyGraph(scene.SupplyGraph.Nodes,edges.ToArray(),scene.Electrical.Sources,scene.Prismatics,scene.PrismaticDrives,scene.Revolutes,scene.RevoluteDrives,[],[]);
        var sourceEndpoint = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(open.Instances.Single(i => i.Id == closing.Source).PartId), closing.Output);
        var targetEndpoint = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(open.Instances.Single(i => i.Id == closing.Target).PartId), closing.Input);
        var sourceNode = open.Instances.Identities[closing.Source].Supply[sourceEndpoint.Node].Node;
        var targetNode = open.Instances.Identities[closing.Target].Supply[targetEndpoint.Node].Node;
        var looped=edges.Append(new SupplyEdge(sourceNode,targetNode,targetEndpoint.Terminal)).ToArray();
        var invariant=Assert.Throws<ArgumentException>(()=>new CompiledSupplyGraph(scene.SupplyGraph.Nodes,looped,scene.Electrical.Sources,scene.Prismatics,scene.PrismaticDrives,scene.Revolutes,scene.RevoluteDrives,[],[]));
        Assert.Equal("A nonmonotone electrical gate lies on a directed cycle.",invariant.Message);
    }

    [Fact]
    public void LawMonotonicityAndUndefinedValuesAreClosed()
    {
        Assert.Equal(NandTruth,new[]{(false,false),(false,true),(true,false),(true,true)}
            .Select(row=>CompiledSupplyGraph.Evaluate(LogicGateOperation.Nand,row.Item1,row.Item2)).ToArray());
        Assert.True(SupplyCycles.IsMonotone(LogicGateOperation.And));
        Assert.False(SupplyCycles.IsMonotone(LogicGateOperation.Nand));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CompiledSupplyGraph.Evaluate((LogicGateOperation)5,true,true));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SupplyCycles.IsMonotone((LogicGateOperation)5));
        Assert.Equal(LogicGateOperation.Nand,DeclaredPhysics.Of(Kind).Electrical!.SupplyGraph!.Nodes.OfType<SupplyLogicDescriptor>().Single().Operation);
        var construction=SwitchMachine(ElectricalInputState.Neither,true);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection,()=>(construction with {Connections=construction.Connections.With(Link(1,Gate,new PortId("invalid")))}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection,()=>(construction with {Connections=construction.Connections.With(
            new(new(3),PortId.ActivationOut,new(Gate),PortId.ActivationIn,WorkshopConnectionDomain.Activation))}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        Assert.DoesNotContain(DeclaredPorts.Current.Of(Kind).ToArray(),port=>port.Domain==WorkshopConnectionDomain.Activation);
    }

    /// <summary>Supplemental battery-enabled machine (the conditions are batteries) for presentation reads.</summary>
    internal static WorkshopConstruction BatteryMachine()=>
        new(new(2),WorkshopCadenceSettings.Default(),new(
            Battery(1,-8,false),Battery(2,-5,false),Battery(3,-2,true),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(4),3,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(Consumer),9,3,0,0,0,0,1)),
            Connections:new(Link(1,4,PortId.FirstIn),Link(2,4,PortId.SecondIn),Link(3,4),Link(4,Consumer)));

    [Fact]
    public async Task CommittedReadsFollowEveryRowAndAdmissionIsNeutral()
    {
        var construction=BatteryMachine();
        ElectricalWorkshopControls(out var none,out var first,out var both,out var noSupply);
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,(none,3),(first,3),(both,3),(noSupply,3));
        var expected=new[]{(ElectricalInputState.Neither,true,true),(ElectricalInputState.FirstOnly,true,true),
            (ElectricalInputState.Both,true,false),(ElectricalInputState.Both,false,false)};
        for(var i=0;i<phases.Count;i++)
            Assert.All(phases[i],read=>Assert.Equal(expected[i],(Logic(read,4).Inputs,Logic(read,4).Supplied,Logic(read,4).Active)));
        var (built,_,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,1);
        Assert.Equal((ElectricalInputState.Neither,false,false),(Logic(built,4).Inputs,Logic(built,4).Supplied,Logic(built,4).Active));
        WorkshopMessages.ValidatePresentationOwners(built,CompiledSceneFixture.Compile(construction));
        foreach(var read in phases.SelectMany(rows=>rows)) WorkshopMessages.ValidatePresentationOwners(read,CompiledSceneFixture.Compile(construction));
        var row=Logic(phases[0][^1],4);
        WorkshopRead Replace(WorkshopRead read,ElectricalLogicRead logic)=>read with {Presentation=new(read.Presentation.Actuators,read.Presentation.Loads,[logic])};
        // An And-shaped row (00 supplied but inactive) contradicts the declared Nand law and is refused at admission.
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(phases[0][^1],row with {Active=false}),CompiledSceneFixture.Compile(construction)));
    }

    internal static void ElectricalWorkshopControls(out (GpuBodyId Owner,RunControlValue Value)[] none,out (GpuBodyId Owner,RunControlValue Value)[] first,
        out (GpuBodyId Owner,RunControlValue Value)[] both,out (GpuBodyId Owner,RunControlValue Value)[] noSupply)
    {
        none=[];
        first=[new(new(1),RunControlValue.Of(ElectricalEnable.Enabled))];
        both=[new(new(2),RunControlValue.Of(ElectricalEnable.Enabled))];
        noSupply=[new(new(3),RunControlValue.Of(ElectricalEnable.Disabled))];
    }
}

[Collection<NativeSceneCollectionDefinition>]
public sealed class ElectricalNandPresentationTests(NativeSceneFixture godot)
{
    [Fact]
    public async Task PictogramTruthDotsAndThreeLampsFollowCommittedRowsThroughReset()
    {
        var construction=ElectricalNandTests.BatteryMachine();
        ElectricalNandTests.ElectricalWorkshopControls(out var none,out _,out var both,out _);
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,(none,24),([new(new(1),RunControlValue.Of(ElectricalEnable.Enabled))],24),(both,24));
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);registry.Load();
        var part=registry.Create(ElectricalNandTests.Kind);
        try
        {
            godot.Tree.Root.AddChild(part);
            var face=part.GetNode<Node3D>("Visual");
            var dots=face.GetChildren().OfType<MeshInstance3D>().Where(mesh=>mesh.Name.ToString().StartsWith("TruthDot",StringComparison.Ordinal)).ToArray();
            Assert.Equal(new[]{-.21f,-.07f,.07f},dots.Select(dot=>dot.Position.X).ToArray());
            Assert.All(dots,dot=>{Assert.Equal(-.4f,dot.Position.Y);
                Assert.Equal(.07f,dot.Mesh!.GetAabb().Size.X,4);
                Assert.Equal(new Color(.91f,.718f,.392f),Assert.IsType<StandardMaterial3D>(dot.GetActiveMaterial(0)).AlbedoColor);});
            var strokes=part.GetNode<Node3D>("Visual/Pictogram").GetChildren().OfType<MeshInstance3D>().ToArray();
            Assert.Equal(13,strokes.Length); // two input stubs, back, top, bottom, six arc segments, bubble, output stub
            Assert.Single(strokes,stroke=>stroke.Name == "Bubble");
            Assert.All(strokes,stroke=>Assert.Equal(new Color(.161f,.224f,.329f),Assert.IsType<StandardMaterial3D>(stroke.GetActiveMaterial(0)).AlbedoColor));
            Assert.Null(part.GetNodeOrNull("Visual/UpperPath")); // no Both Gate converging bars
            Color Colour(string node)=>Assert.IsType<StandardMaterial3D>(part.GetNode<MeshInstance3D>("Visual/"+node).MaterialOverride).AlbedoColor;
            var slate=new Color("#556573");var gold=new Color("#f7cb52");
            WorkshopDeclaredPresentation? evaluator=null;var publication=0UL;
            foreach(var (phase,first,second,output) in new[]{(phases[0],slate,slate,gold),(phases[1],gold,slate,gold),(phases[2],gold,gold,slate)})
            {
                foreach (var read in phase)
                {
                    var response=BothGatePresentationTests.Response(read,++publication);
                    if(evaluator is null) evaluator=new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), CompiledSceneFixture.Compile(construction),response);
                    else evaluator.Accept(response);
                    foreach(var sample in evaluator.Advance(new PhysicalTime(read.Tick.Value * construction.Settings.PhysicalStepsPerCommit)))
                        if(sample.Owner.Value==4) part.ApplyDeclaredProperty(sample.Binding,sample.Value);
                }
                Assert.Equal(first,Colour("FirstLamp"));Assert.Equal(second,Colour("SecondLamp"));Assert.Equal(output,Colour("OutputLamp"));
            }
            var (built,_,reset,_)=await WorkshopIntegrationHarness.ObserveReset(construction,2);
            evaluator=new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), CompiledSceneFixture.Compile(construction),BothGatePresentationTests.Response(reset,1));
            // One second past the reset read, on the presentation's own physical clock.
            foreach(var sample in evaluator.Advance(AnimationTestTime.Seconds(reset.Tick.Value/120d+1))) if(sample.Owner.Value==4) part.ApplyDeclaredProperty(sample.Binding,sample.Value);
            Assert.Equal(built.Presentation.Actuators.ToArray(), reset.Presentation.Actuators.ToArray());
        Assert.Equal(built.Presentation.Loads.ToArray(), reset.Presentation.Loads.ToArray());
        Assert.Equal(built.Presentation.Logic.ToArray(), reset.Presentation.Logic.ToArray());
            foreach(var node in new[]{"FirstLamp","SecondLamp","OutputLamp"}) Assert.Equal(slate,Colour(node));
        }
        finally {part.Free();}
    }
}
