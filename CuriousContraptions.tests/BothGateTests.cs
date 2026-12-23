using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Electrical;
using Godot;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

public sealed class BothGateTests
{
    /// <summary>CAT-013 (shared by all five supplied gates): the declared colliders in order: the body and foot boxes, then the parts
    /// that stand proud of the body (visible = solid): the face panel, the first, second and output lamps, and the first, second,
    /// power and output port sockets.</summary>
    [Theory]
    [InlineData("both_gate")]
    [InlineData("electrical_nand")]
    [InlineData("electrical_nor")]
    [InlineData("electrical_or")]
    [InlineData("electrical_xor")]
    public void EverySuppliedGateDeclaresItsBodyFootAndProudPartsInOrder(string gate)
    {
        var colliders = DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId(gate));
        Assert.Equal(10, colliders.Count);
        TestBundle.AssertCollider(colliders[0], ColliderShapeKind.Box, 0f, new(.85f, .65f, .325f), new(0f, 0f, 0f));
        TestBundle.AssertCollider(colliders[1], ColliderShapeKind.Box, 0f, new(.925f, .08f, .425f), new(0f, -.75f, 0f));
        TestBundle.AssertCollider(colliders[2], ColliderShapeKind.Box, 0f, new(.725f, .525f, .02f), new(0f, 0f, .35f));
        TestBundle.AssertCollider(colliders[3], ColliderShapeKind.Sphere, .09f, default, new(-.48f, .3f, .42f));
        TestBundle.AssertCollider(colliders[4], ColliderShapeKind.Sphere, .09f, default, new(-.48f, -.3f, .42f));
        TestBundle.AssertCollider(colliders[5], ColliderShapeKind.Sphere, .09f, default, new(.48f, 0f, .42f));
        TestBundle.AssertCollider(colliders[6], ColliderShapeKind.Sphere, .075f, default, new(-.94f, .35f, 0f));
        TestBundle.AssertCollider(colliders[7], ColliderShapeKind.Sphere, .075f, default, new(-.94f, -.35f, 0f));
        TestBundle.AssertCollider(colliders[8], ColliderShapeKind.Sphere, .075f, default, new(0f, -.75f, .55f));
        TestBundle.AssertCollider(colliders[9], ColliderShapeKind.Sphere, .075f, default, new(.94f, 0f, 0f));
    }

    internal static readonly PartId Kind=new("both_gate");
    internal static WorkshopConnection Link(ulong source,ulong target,PortId input=default)=>
        new(new(source),new PortId("Supply"),new(target),input == default ? new PortId("PowerIn") : input,WorkshopConnectionDomain.Electrical);
    internal static WorkshopConstruction Machine(GateConditions inputs=GateConditions.Both,bool supply=true)=>
        new(new(2),WorkshopCadenceSettings.Default(),new(
            Battery(1,-8,(inputs & GateConditions.FirstOnly)!=0),
            Battery(2,-5,(inputs & GateConditions.SecondOnly)!=0),
            Battery(3,-2,supply),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(4),3,3,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(5),9,3,0,0,0,0,1)),
            Connections:new(Link(1,4,GatePorts.First),Link(2,4,GatePorts.Second),Link(3,4),Link(4,5)));
    private static WorkshopGenericInstance Battery(ulong id,float x,bool enabled)=>PlacedParts.Battery(new(id), (float)(x), 3, 0, enabled: enabled?ElectricalEnable.Enabled:ElectricalEnable.Disabled);
    internal static ElectricalLogicRead Logic(WorkshopRead read,ulong owner=4)=>read.Presentation.Logic.ToArray().Single(row=>row.Owner.Value==owner);
    private static ActuatorDriveRead Drive(WorkshopRead read)=>read.Presentation.Actuators.ToArray().Single(row=>row.Owner.Value==5);
    private static float BladeY(WorkshopRead read) =>
        3f + read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == 5).Coordinate;

    [Theory]
    [InlineData(GateConditions.Neither,false)]
    [InlineData(GateConditions.FirstOnly,false)]
    [InlineData(GateConditions.SecondOnly,false)]
    [InlineData(GateConditions.Both,false)]
    [InlineData(GateConditions.Neither,true)]
    [InlineData(GateConditions.FirstOnly,true)]
    [InlineData(GateConditions.SecondOnly,true)]
    [InlineData(GateConditions.Both,true)]
    public async Task SeparateConditionsAndEnergyDriveActualConsumer(GateConditions inputs,bool supply)
    {
        var construction=Machine(inputs,supply);var expected=inputs==GateConditions.Both && supply;
        var saved=new WorkshopSavedConstruction(construction,new(6));
        var bytes=WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);var loaded=WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);
        Assert.Equal(saved,loaded);
        var (built,reads,reset,_)=await WorkshopIntegrationHarness.ObserveReset(loaded.Construction,120);
        Assert.Equal(GateConditions.Neither, Logic(built).Conditions());
        Assert.False(Logic(built).Supplied);
        Assert.False(Logic(built).Active);
        Assert.All(reads,read=>
        {
            Assert.Equal(inputs,Logic(read).Conditions());Assert.Equal(supply,Logic(read).Supplied);
            Assert.Equal(expected,Logic(read).Active);Assert.Equal(expected,Drive(read).SupplyClosed);
        });
        if(expected) Assert.True(BladeY(reads[^1])>BladeY(built)+.2f);
        else Assert.True(MathF.Abs(BladeY(reads[^1])-BladeY(built))<.01f);
        NoFixedCapacityTests.AssertSameState(built,reset,"Both gate Reset");
        Assert.Equal(built.Presentation.Actuators.ToArray(), reset.Presentation.Actuators.ToArray());
        Assert.Equal(built.Presentation.Loads.ToArray(), reset.Presentation.Loads.ToArray());
        Assert.Equal(built.Presentation.Logic.ToArray(), reset.Presentation.Logic.ToArray());
    }

    [Fact]
    public async Task MissingBottomWireNeverConvertsConditionsIntoEnergy()
    {
        var construction=Machine();construction=construction with {Connections=construction.Connections.Without(Link(3,4))};
        var (built,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,120);
        Assert.All(reads,read=>{Assert.Equal(GateConditions.Both,Logic(read).Conditions());Assert.False(Logic(read).Supplied);Assert.False(Drive(read).SupplyClosed);});
        Assert.True(MathF.Abs(BladeY(reads[^1])-BladeY(built))<.01f);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public async Task ChainedReconvergenceAndMutualCyclesRetractWithoutOrderDelay(bool cycle,bool reverse)
    {
        var construction=Machine();
        var parts=construction.Instances.Concat(new IWorkshopInstance[]{WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(6),6,3,-3,0,0,0,1)}).ToArray();
        var links=construction.Connections.Where(link=>link.Target.Value!=5).ToList();
        links.AddRange([Link(4,6,GatePorts.First),Link(4,6,GatePorts.Second),Link(3,6),Link(6,5)]);
        if(cycle) links.AddRange([Link(6,4,GatePorts.First),Link(6,4,GatePorts.Second),Link(6,4)]);
        if(reverse)
        {
            GpuBodyId Id(GpuBodyId value)=>value.Value switch {4=>new(6),6=>new(4),_=>value};
            parts=parts.Select(part=>part is WorkshopGenericInstance generic && generic.PartId==Kind
                ? (IWorkshopInstance)(generic with {Id=Id(generic.Id)}):part).ToArray();
            links=links.Select(link=>link with {Source=Id(link.Source),Target=Id(link.Target)}).Reverse().ToList();
            Array.Reverse(parts);
        }
        construction=construction with {Instances=new(parts),Connections=new(links.ToArray())};
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,([],90),
            ([new(new(1),RunControlValue.Of(ElectricalEnable.Disabled)),new(new(2),RunControlValue.Of(ElectricalEnable.Disabled)),new(new(3),RunControlValue.Of(ElectricalEnable.Disabled))],10),
            ([new(new(1),RunControlValue.Of(ElectricalEnable.Enabled)),new(new(2),RunControlValue.Of(ElectricalEnable.Enabled)),new(new(3),RunControlValue.Of(ElectricalEnable.Enabled))],30));
        Assert.All(phases[0],read=>Assert.True(Drive(read).SupplyClosed));
        Assert.All(phases[1],read=>
        {
            Assert.False(Drive(read).SupplyClosed);
            Assert.All(read.Presentation.Logic.ToArray(),row=>Assert.Equal(GateReads.Read(row.Node,row.Owner,GateConditions.Neither,false,false),row));
        });
        Assert.All(phases[2],read=>Assert.True(Drive(read).SupplyClosed));
        Assert.True(BladeY(phases[0][^1])>BladeY(phases[0][0])+.2f);
        var noSource=construction with {Connections=new(construction.Connections.Where(link=>link.Source.Value is not (1 or 2 or 3)).ToArray())};
        var (_,unseeded,_,_)=await WorkshopIntegrationHarness.ObserveReset(noSource,10);
        Assert.All(unseeded,read=>Assert.False(Drive(read).SupplyClosed));
    }

    [Fact]
    public async Task OpeningPoweredContactRetractsMutualLoopWhileSourcesRemainEnabled()
    {
        var construction=HoldTimerTests.Construction(.5f);
        var parts=construction.Instances.Concat(new IWorkshopInstance[]{
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(7),-6,3,-3,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind,new(8),-9,3,-3,0,0,0,1)}).ToArray();
        var links=construction.Connections.Where(link=>link.Domain==WorkshopConnectionDomain.Activation).ToList();
        links.AddRange([Link(4,3),Link(4,7,GatePorts.First),Link(4,7,GatePorts.Second),
            Link(3,7),Link(7,8,GatePorts.First),Link(7,8,GatePorts.Second),Link(3,8),
            Link(8,7),Link(8,5)]);
        construction=construction with {Instances=new(parts),Connections=new(links.ToArray())};
        var (built,reads,reset,_)=await WorkshopIntegrationHarness.ObserveReset(construction,180);
        var active=reads.First(read=>HoldTimerTests.State(read).Phase==ActivationTimerPhase.Counting);
        var due=HoldTimerTests.State(active).DueTick;
        Assert.Contains(reads,read=>Drive(read).SupplyClosed);
        Assert.True(BladeY(reads.Single(read=>read.Tick.Value==due-1))>BladeY(built)+.02f);
        foreach(var read in reads.Where(read=>read.Tick.Value>=due).Take(10))
        {
            Assert.Equal(GateConditions.Both,Logic(read,7).Conditions());
            Assert.False(Logic(read,7).Supplied);Assert.False(Logic(read,7).Active);
            Assert.Equal(GateConditions.Neither,Logic(read,8).Conditions());
            Assert.False(Drive(read).SupplyClosed);
        }
        Assert.Equal(10,reads.Count(read=>read.Tick.Value>=due && read.Tick.Value<due+10));
        NoFixedCapacityTests.AssertSameState(built,reset,"contact-opening cycle Reset");
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task CommittedLatchSetResetAndSupplyRestorationDriveBothGate(SimulationCadence cadence)
    {
        var construction=Machine();
        construction = construction with { Settings = construction.Settings with { Simulation = cadence } };
        var rate = (ulong)construction.Settings.SimulationRate.Numerator;
        construction=construction with {Instances=new(construction.Instances.Concat(new IWorkshopInstance[]{
            PlacedParts.Latch(new(6),-9,3,3,0,0,0,1),
            PlacedParts.Clock(new(7),-6,3,3,0,0,0,1,1f),
            PlacedParts.Clock(new(8),-3,3,3,0,0,0,1,1.5f)}).ToArray()),
            Connections=construction.Connections.Without(Link(3,4)).With(Link(3,6)).With(Link(6,4))
                .With(Link(1,7)).With(Link(1,8))
                .With(new(new(7),new PortId("ActivationOut"),new(6),new PortId("SetIn"),WorkshopConnectionDomain.Activation))
                .With(new(new(8),new PortId("ActivationOut"),new(6),new PortId("ResetIn"),WorkshopConnectionDomain.Activation))};
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,([],(int)(rate + rate / 6)),
            ([new(new(3),RunControlValue.Of(ElectricalEnable.Disabled))],(int)(rate / 12)),([new(new(3),RunControlValue.Of(ElectricalEnable.Enabled))],(int)(rate / 3)));
        var reads=phases.SelectMany(rows=>rows).ToArray();
        WorkshopRead At(ulong tick)=>reads.Single(read=>read.Tick.Value==tick);
        Assert.False(Drive(At(rate)).SupplyClosed);Assert.True(Drive(At(rate + 1)).SupplyClosed);
        Assert.True(BladeY(At(rate + rate / 6))>BladeY(At(rate))+.02f);
        Assert.All(phases[1],read=>{Assert.Equal(GateConditions.Both,Logic(read).Conditions());Assert.False(Drive(read).SupplyClosed);});
        Assert.True(Drive(At(rate + rate / 4 + 1)).SupplyClosed);
        Assert.True(Drive(At(rate * 3 / 2)).SupplyClosed);Assert.False(Drive(At(rate * 3 / 2 + 1)).SupplyClosed);
        Assert.All(reads.Where(read=>read.Tick.Value>=rate * 3 / 2 + 1),read=>Assert.False(Logic(read).Active));
    }

    [Fact]
    public void EnergyProvenanceIgnoresBothConditionSourcesAndUndefinedRulesReject()
    {
        var construction=Machine();
        var clock=PlacedParts.Clock(new(7),12,3,0,0,0,0,1,1f);
        construction=construction with {Instances=new(construction.Instances.Append(clock).ToArray()),Connections=construction.Connections.With(Link(4,7))};
        var topology=WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, construction,DeclaredPhysics.Of);
        var clockNode = construction.Instances.Identities[clock.Id].Supply.Values.First().Node;
        var sourceId = construction.Instances.Identities[new GpuBodyId(3)].Supply.Values.First().Source;
        Assert.Equal(new[]{sourceId},topology.UpstreamSources(clockNode));
        var gateNode = construction.Instances.Identities[new GpuBodyId(4)].Supply.Values.First().Node;
        Assert.Equal(gateNode,WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction).Nodes.ToArray().Single(row=>row.Owner==clock.Id).PowerProvider);
        var conditionOnly=construction with {Connections=construction.Connections.Without(Link(3,4))};
        Assert.Empty(WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, conditionOnly,DeclaredPhysics.Of).UpstreamSources(clockNode));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CompiledSupplyGraph.Evaluate((LogicGateOperation)255,[true,true]));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection,()=> (construction with {Connections=construction.Connections.With(Link(1,4,GatePorts.First))}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection,()=> (construction with {Connections=construction.Connections.With(Link(1,4,new PortId("invalid")))}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        Assert.DoesNotContain(DeclaredPorts.Current.Of(Kind).ToArray(),port=>port.Domain==WorkshopConnectionDomain.Activation);
    }
    [Fact]
    public async Task DeclaredReadAdmissionRejectsMissingForeignAndInconsistentRows()
    {
        var construction=Machine();var (built,reads,_,_)=await WorkshopIntegrationHarness.ObserveReset(construction,2);
        WorkshopMessages.ValidatePresentationOwners(built,CompiledSceneFixture.Compile(construction));
        var read=reads[^1];var row=Logic(read);
        WorkshopMessages.ValidatePresentationOwners(read,CompiledSceneFixture.Compile(construction));
        WorkshopRead Replace(params ElectricalLogicRead[] rows)=>read with {Presentation=new(read.Presentation.Actuators,read.Presentation.Loads,rows)};
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(),CompiledSceneFixture.Compile(construction)));
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(row with {Owner=new(99)}),CompiledSceneFixture.Compile(construction)));
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(row with {Active=false}),CompiledSceneFixture.Compile(construction)));
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(row.WithConditions(GateConditions.Neither)),CompiledSceneFixture.Compile(construction)));
        Assert.Throws<ArgumentException>(()=>new PhysicsPresentationRead([],[],[row with {Powered=[0b100u]}]));
        Assert.Throws<ArgumentException>(()=>WorkshopMessages.ValidatePresentationOwners(Replace(row with {InputCount=3,Powered=[0b11u]}),CompiledSceneFixture.Compile(construction)));
        Assert.Throws<ArgumentException>(()=>new PhysicsPresentationRead([],[],[row,row]));
        var response=BothGatePresentationTests.Response(read,1) with {Scene=CompiledSceneFixture.Compile(construction)};
        var decoded=WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response));
        Assert.Equal(read.Presentation.Actuators.ToArray(), decoded.Read.Presentation.Actuators.ToArray());
        Assert.Equal(read.Presentation.Loads.ToArray(), decoded.Read.Presentation.Loads.ToArray());
        Assert.Equal(read.Presentation.Logic.ToArray(), decoded.Read.Presentation.Logic.ToArray());
        Assert.Throws<ArgumentException>(()=>WorkshopWireFlatBuffers.EncodeResponse(response with {Read=Replace(row with {Active=false})}));
    }

    [Fact]
    public async Task DiscardAndFailedReadNeverPublishCandidatePower()
    {
        var transport=new HoldTimerTests.GatedRealTransport();
        await using var device=new WorkshopGpuDevice(transport,new(101,206));
        var profile=new WorkshopGpuProfile(SimulationCadence.Hz120,PhysicalStepProfile.Canonical480Hz,new(1));
        var admitted=await device.Admit(CompiledSceneFixture.Compile(Machine()),new(1),profile,new(1));
        var committed=admitted.Read;device.Commit(admitted.Sequence);device.Discard(admitted.Sequence);
        var on=new WorkshopTickControls([ElectricalEnable.Enabled,ElectricalEnable.Enabled,ElectricalEnable.Enabled]);
        var off=new WorkshopTickControls([ElectricalEnable.Disabled,ElectricalEnable.Disabled,ElectricalEnable.Disabled]);
        var candidate=await device.Advance(committed,new(2),on);
        Assert.True(Logic(candidate.Read).Active);device.Discard(candidate.Sequence);
        transport.FailRead=true;
        await Assert.ThrowsAsync<InvalidOperationException>(async()=>await device.Advance(committed,new(3),on));
        var recovery=await device.Advance(committed,new(4),off);
        Assert.Equal(1UL,recovery.Read.Tick.Value);Assert.False(Logic(recovery.Read).Active);
        Assert.Equal(GateConditions.Neither,Logic(committed).Conditions());Assert.False(Logic(committed).Active);
        device.Commit(recovery.Sequence);device.Discard(recovery.Sequence);
    }

}


[Collection<NativeSceneCollectionDefinition>]
public sealed class BothGatePresentationTests(NativeSceneFixture godot)
{
    internal static WorkshopResponse Response(WorkshopRead read,ulong publication)=>
        new(default,WorkshopResponseKind.Read,new(WorkshopCommandOutcome.Applied,WorkshopRejection.None),
            WorkshopSimulationPhase.Running,read,new(101,206),new(publication),new(1),new(1),new(1),new(read.Tick.Value));

    [Fact]
    public async Task ThreeNativeLampsFollowCommittedInputsAndSupplyThroughHideAndReset()
    {
        var construction=BothGateTests.Machine();
        var phases=await WorkshopIntegrationHarness.ObservePhases(construction,([],60),
            ([new(new(3),RunControlValue.Of(ElectricalEnable.Disabled))],60),([new(new(1),RunControlValue.Of(ElectricalEnable.Disabled))],2));
        var first=phases[0][0];var noSupply=phases[1][0];var secondOnly=phases[2][0];
        var evaluator=new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), CompiledSceneFixture.Compile(construction),Response(first,1));
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);registry.Load();
        var part=registry.Create(BothGateTests.Kind);var control=registry.Create(BothGateTests.Kind);
        try
        {
            godot.Tree.Root.AddChild(part);godot.Tree.Root.AddChild(control);
            Color Colour(MachinePart owner,string node)=>Assert.IsType<StandardMaterial3D>(owner.GetNode<MeshInstance3D>("Visual/"+node).MaterialOverride).AlbedoColor;
            void Apply(double time)
            { foreach(var sample in evaluator.Advance(AnimationTestTime.Seconds(time))) if(sample.Owner.Value==4) part.ApplyDeclaredProperty(sample.Binding,sample.Value); }
            var start=first.Tick.Value / 120d;
            // ENGINE-ONE-WAY-INSTALL D8: an evaluator installed at a lit read draws its lamps lit from its first sample; the lamps'
            // 0.1 s clip is observed below, when the first input turns off.
            Apply(start);
            Assert.Equal(new Color("#f7cb52"),Colour(part,"OutputLamp"));
            var time=start+.11;
            Apply(time);
            Assert.Equal(new Color("#f7cb52"),Colour(part,"FirstLamp"));Assert.Equal(new Color("#f7cb52"),Colour(part,"SecondLamp"));Assert.Equal(new Color("#f7cb52"),Colour(part,"OutputLamp"));
            Assert.Equal(new Color("#556573"),Colour(control,"OutputLamp")); // No property delivery cannot fake a powered lamp.
            var target=WorkshopDeclaredPresentation.Targets(CompiledSceneFixture.Compile(construction)).First(row=>row.Owner.Value==4).Target;
            // Each new control is admitted at its real committed boundary, after previous visual samples.
            time=noSupply.Tick.Value / 120d;
            evaluator.SetVisible(target,AnimationProperty.ColourRed,false);evaluator.Accept(Response(noSupply,2));
            Assert.DoesNotContain(evaluator.Advance(AnimationTestTime.Seconds(time)),sample=>sample.Owner.Value==4);
            evaluator.SetVisible(target,AnimationProperty.ColourRed,true);Apply(time+.11);
            Assert.Equal(new Color("#f7cb52"),Colour(part,"FirstLamp"));Assert.Equal(new Color("#f7cb52"),Colour(part,"SecondLamp"));Assert.Equal(new Color("#556573"),Colour(part,"OutputLamp"));
            time=secondOnly.Tick.Value / 120d;
            evaluator.Accept(Response(secondOnly,3));
            Apply(time+.025);
            Assert.InRange(Colour(part,"FirstLamp").R,float.Lerp(85f/255f,247f/255f,1-.103515625f)-.00001f,float.Lerp(85f/255f,247f/255f,1-.103515625f)+.00001f);
            Apply(time+.05);
            Assert.InRange(Colour(part,"FirstLamp").R,float.Lerp(85f/255f,247f/255f,.5f)-.00001f,float.Lerp(85f/255f,247f/255f,.5f)+.00001f);
            Apply(time+.11);
            Assert.Equal(new Color("#556573"),Colour(part,"FirstLamp"));Assert.Equal(new Color("#f7cb52"),Colour(part,"SecondLamp"));
            Assert.Throws<ArgumentException>(()=>evaluator.Accept(Response(first,4)));
            Assert.Equal(new Color("#556573"),Colour(part,"OutputLamp"));
            var paused=Response(secondOnly,3) with {Kind=WorkshopResponseKind.Acknowledgement,Sequence=new(1),
                Publication=default,Projection=new(2),Phase=WorkshopSimulationPhase.Paused};
            evaluator.ValidateRebind(CompiledSceneFixture.Compile(construction),paused);evaluator.Rebind(CompiledSceneFixture.Compile(construction),paused);Apply(time+.2);
            Assert.Equal(new Color("#556573"),Colour(part,"FirstLamp"));Assert.Equal(new Color("#f7cb52"),Colour(part,"SecondLamp"));
            var loaded=WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction,new(6))));
            var (built,_,reset,_)=await WorkshopIntegrationHarness.ObserveReset(loaded.Construction,2);
            evaluator=new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), CompiledSceneFixture.Compile(loaded.Construction),Response(reset,1));Apply(time+1);
            Assert.Equal(GateConditions.Neither,BothGateTests.Logic(built).Conditions());
            foreach(var node in new[]{"FirstLamp","SecondLamp","OutputLamp"}) Assert.Equal(new Color("#556573"),Colour(part,node));
        }
        finally {part.Free();control.Free();}
    }
}
