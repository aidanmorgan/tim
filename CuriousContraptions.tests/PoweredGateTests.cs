using System;
using System.Linq;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class PoweredGateTests(NativeSceneFixture godot)
{
    [Fact]
    public void PartRegistry_DiscoversPoweredGateDefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("powered_gate")));
        var def = registry.Definitions[new PartId("powered_gate")];
        Assert.Equal(new PartId("powered_gate"), def.PartId);
        Assert.Equal("powered_gate", def.Id);
        Assert.Equal("Powered gate", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Motion, def.Category);
        Assert.Equal("Electricity retracts the gold shutter. Without power it returns closed, stopping if a ball blocks its path. Its mouths snap to tubes.", def.Description);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("powered_gate"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("powered_gate"), part.PartId);
            Assert.Equal(1.5f, part.PickRadius);

            var visual = part.FindChild("Visual", recursive: false) as Node3D;
            Assert.NotNull(visual);
            Assert.NotNull(visual.FindChild("Visual_Sleeve", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Collar_Start", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Collar_End", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Housing", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Rail_Start", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Rail_End", recursive: false));
            Assert.NotNull(visual.FindChild("Blade", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Blade", recursive: true));
            Assert.NotNull(visual.FindChild("Visual_Socket", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Indicator", recursive: false));
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void PoweredGateScene_ExtractsItsSleeveCollarsFrameSocketsAndThreePortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/PoweredGate/powered_gate.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            // Eight frame colliders: the sleeve Tube and two collar Tubes (engine-hollow-shapes), the housing, two rails, and
            // (elements-visible-solid) the PowerIn socket and the indicator spheres.
            Assert.Equal(8, colliders.Count);

            // The sleeve: the 0.65 m bore to the drawn 0.70 m wall over its 0.4 m half-length; each collar: the bore to the drawn
            // 0.78 m over its 0.09 m half-length at x ∓0.4, reaching the mouths at ∓0.49. All about local X.
            var x = System.Numerics.Vector3.UnitX;
            TestBundle.AssertHollow(colliders[0], ColliderShapeKind.Tube, .7f, new(.65f, .4f, 0f), System.Numerics.Vector3.Zero, x);
            TestBundle.AssertHollow(colliders[1], ColliderShapeKind.Tube, .78f, new(.65f, .09f, 0f), new(-.4f, 0, 0), x);
            TestBundle.AssertHollow(colliders[2], ColliderShapeKind.Tube, .78f, new(.65f, .09f, 0f), new(.4f, 0, 0), x);

            var housing = colliders[3];
            Assert.Equal(ColliderShapeKind.Box, housing.ShapeKind);
            Assert.Equal(new MetreVector(0.4f, 0.325f, 0.9f), housing.HalfExtents);
            Assert.Equal(0f, housing.LocalPose.Translation.X);
            Assert.Equal(1.65f, housing.LocalPose.Translation.Y);
            Assert.Equal(0f, housing.LocalPose.Translation.Z);

            var railStart = colliders[4];
            Assert.Equal(ColliderShapeKind.Box, railStart.ShapeKind);
            Assert.Equal(new MetreVector(0.12f, 0.85f, 0.06f), railStart.HalfExtents);
            Assert.Equal(-0.82f, railStart.LocalPose.Translation.Z);

            var railEnd = colliders[5];
            Assert.Equal(ColliderShapeKind.Box, railEnd.ShapeKind);
            Assert.Equal(new MetreVector(0.12f, 0.85f, 0.06f), railEnd.HalfExtents);
            Assert.Equal(0.82f, railEnd.LocalPose.Translation.Z);

            Assert.Equal(3, ports.Count);
            Assert.True(ports.ContainsKey("PowerIn"));
            Assert.True(ports.ContainsKey("mouth_start"));
            Assert.True(ports.ContainsKey("mouth_end"));

            Assert.Equal(new Vector3(0, 1.65f, 0.92f), ports["PowerIn"].Position);
            Assert.Equal(new Vector3(-0.49f, 0, 0), ports["mouth_start"].Position);
            Assert.Equal(new Vector3(0.49f, 0, 0), ports["mouth_end"].Position);
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void CanonicalColliders_MatchSceneExtractedColliders()
    {
        var canonical = DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("powered_gate"));
        Assert.Equal(8, canonical.Count);
        Assert.Equal(canonical, DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("powered_gate")));
    }

    [Fact]
    public void Ports_DeclareSinglePowerInInput()
    {
        var ports = DeclaredPorts.Current.Of(new PartId("powered_gate"));
        Assert.Equal(1, ports.Length);
        var port = ports[0];
        Assert.Equal(new PortId("PowerIn"), port.Id);
        Assert.Equal(WorkshopConnectionDomain.Electrical, port.Domain);
        Assert.Equal(WorkshopPortDirection.Input, port.Direction);

        var localPos = DeclaredPorts.Current.LocalPosition(new PartId("powered_gate"), new PortId("PowerIn"));
        Assert.Equal(new System.Numerics.Vector3(0f, 1.65f, 0.92f), localPos);
    }

    [Fact]
    public void Connections_AcceptsElectricalAndRejectsActivation()
    {
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(2), 2, 0, 0);
        var switchPart = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(3), -2, 0, 0, 0, 0, 0, 1);

        var instances = new WorkshopInstances(gate, battery, switchPart);

        // Valid electrical connection from battery Supply to gate PowerIn
        var validConn = new WorkshopConnection(battery.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var validConnections = new WorkshopConnections(validConn);
        validConnections.Validate(RuntimeTestServices.Core.Supply, instances);

        // Invalid: Activation connection to gate PowerIn must be rejected
        var invalidConn = new WorkshopConnection(switchPart.Id, new PortId("ActivationOut"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Activation);
        var invalidConnections = new WorkshopConnections(invalidConn);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => invalidConnections.Validate(RuntimeTestServices.Core.Supply, instances));
    }

    [Fact]
    public void PhysicsCompiler_CompilesGateWithDynamicBladeAndPrismaticJoint()
    {
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 0, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(2), 0, 3, 0, 0, 0, 0, 1);

        var construction = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([gate, ball]));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 1));

        // Bodies: plane + ball + gate frame + gate blade = 4 bodies
        Assert.Equal(4, scene.Bodies.Length);
        var gateFrame = scene.Bodies.ToArray().Single(b => b.Id == gate.Id);
        Assert.Equal(RigidMotionKind.Static, gateFrame.Motion);

        var bladeId = scene.Prismatics.ToArray().Single(joint => joint.BodyA == gate.Id).BodyB;
        var gateBlade = scene.Bodies.ToArray().Single(b => b.Id == bladeId);
        Assert.Equal(RigidMotionKind.Dynamic, gateBlade.Motion);
        Assert.Equal(1f, gateBlade.Mass.Value);
        Assert.Equal(0f, gateBlade.LinearDrag.Value); // Unwired -> 0 drag

        // Plane + Basketball sphere (its seam is printed) + blade + eight frame boxes.
        Assert.Equal(11, scene.Colliders.Length);
        var payloadShapes = scene.Colliders.ToArray().Where(c => c.Body == ball.Id).ToArray();
        Assert.Equal(ColliderShapeKind.Sphere, Assert.Single(payloadShapes).Shape);
        var bladeCollider = scene.Colliders.ToArray().Single(c => c.Body == bladeId);
        Assert.Equal(ColliderShapeKind.Box, bladeCollider.Shape);
        Assert.Equal(new MetreVector(0.06f, 0.72f, 0.72f), bladeCollider.HalfExtents);

        // Prismatic joint
        var joint = Assert.Single(scene.Prismatics.ToArray());
        Assert.Equal(gate.Id, joint.BodyA);
        Assert.Equal(bladeId, joint.BodyB);
        Assert.Equal(0f, joint.Lower);
        Assert.Equal(1.55f, joint.Upper);
        Assert.Equal(14f, joint.Stiffness);
        Assert.Equal(4f, joint.Damping);
        Assert.Equal(ConnectedCollision.Disabled, joint.Collision);

        // Electrical bindings: gate is not a contact work store, so bindings must be empty
        Assert.Empty(scene.Electrical.Bindings.ToArray());
    }

    private static WorkshopConnection Supply(GpuBodyId source, GpuBodyId target) =>
        new(source, new PortId("Supply"), target, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
    private static WorkshopGenericInstance Gate(ulong id, double z = 0) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(id), 0, 0, (float)(z), 0, 0, 0, 1);
    private static WorkshopGenericInstance Battery(ulong id, ElectricalEnable enabled, double z = 0) =>
        PlacedParts.Battery(new(id), 2, 0, (float)(z), enabled: enabled);

    // Story 9R.3: a battery wired straight to the gate compiles one Direct route row whatever its authored enable; the blade
    // carries no mode-encoding drag and the gate (an actuator, not a contact work store) has no electrical binding.
    [Theory]
    [InlineData(ElectricalEnable.Disabled)]
    [InlineData(ElectricalEnable.Enabled)]
    public void DeclaredDirectGraphFollowsOnlyItsSource(ElectricalEnable authored)
    {
        var gate=Gate(1); var battery=Battery(2,authored);
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1),WorkshopCadenceSettings.Default(),new(gate,battery),
            Connections:new(Supply(battery.Id,gate.Id))),new(1,1));
        Assert.Equal(2,scene.SupplyGraph.Nodes.Length);
        Assert.Equal(battery.Id,Assert.Single(scene.SupplyGraph.Nodes.ToArray(),node=>node.Kind==SupplyNodeKind.Source).Owner);
        Assert.Equal(gate.Id,Assert.Single(scene.SupplyGraph.Nodes.ToArray(),node=>node.Kind==SupplyNodeKind.Consumer).Owner);
        bool NoContact(SupplyNodeId owner)=>throw new InvalidOperationException("Direct supply consulted a contact.");
        Assert.True(TickControlComposition.Compose(scene.SupplyGraph,new([ElectricalEnable.Enabled]),NoContact, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0));
        Assert.False(TickControlComposition.Compose(scene.SupplyGraph,new([ElectricalEnable.Disabled]),NoContact, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0));
        Assert.Empty(scene.Electrical.Bindings.ToArray());
        Assert.Equal(0f,scene.Bodies.ToArray().Single(body=>body.Id==scene.Prismatics.ToArray().Single(joint => joint.BodyA == gate.Id).BodyB).LinearDrag.Value);
    }

    [Fact]
    public void TwoDirectCircuitsFollowTheirOwnSources()
    {
        var gate1=Gate(1,-3);var gate2=Gate(2,3);
        var battery1=Battery(3,ElectricalEnable.Enabled,-3);var battery2=Battery(4,ElectricalEnable.Enabled,3);
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1),WorkshopCadenceSettings.Default(),new(gate1,gate2,battery1,battery2),
            Connections:new(Supply(battery1.Id,gate1.Id),Supply(battery2.Id,gate2.Id))),new(1,1));
        var enables=scene.Electrical.Sources.ToArray().Select(source=>source.Owner==battery1.Id?ElectricalEnable.Disabled:ElectricalEnable.Enabled).ToArray();
        var closed=TickControlComposition.Compose(scene.SupplyGraph,new(enables),_=>true, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).DriveSources;
        Assert.Empty(closed[Array.FindIndex(scene.Prismatics.ToArray(),joint=>joint.BodyA==gate1.Id)]);
        // Gate 2 is paid by its own battery only (ENGINE-ROW-KERNEL ruling R1: the PowerIn route's closed sources).
        Assert.Equal([Array.FindIndex(scene.Electrical.Sources.ToArray(),source=>source.Owner==battery2.Id)],
            closed[Array.FindIndex(scene.Prismatics.ToArray(),joint=>joint.BodyA==gate2.Id)]);
    }

    [Theory]
    [InlineData(ElectricalEnable.Disabled)]
    [InlineData(ElectricalEnable.Enabled)]
    public void DeclaredPlateContactRequiresBothSupplyAndCommittedClosure(ElectricalEnable authored)
    {
        var gate=Gate(1);var battery=Battery(2,authored);
        var plate=PlacedParts.Plate(new(3),-2,0,0,.5f);
        var construction=new WorkshopConstruction(new(1),WorkshopCadenceSettings.Default(),new(gate,battery,plate),
            Connections:new(Supply(battery.Id,plate.Id),Supply(plate.Id,gate.Id)));
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction,new(1,1));
        var plateContact = Assert.Single(scene.SupplyGraph.Nodes.ToArray(),node=>node.Kind==SupplyNodeKind.Contact).Id;
        bool Closed(ElectricalEnable enable,bool contact)=>TickControlComposition.Compose(scene.SupplyGraph,
            new([enable]),node=>node==plateContact?contact:throw new InvalidOperationException(), PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0);
        Assert.True(Closed(ElectricalEnable.Enabled,true));Assert.False(Closed(ElectricalEnable.Enabled,false));Assert.False(Closed(ElectricalEnable.Disabled,true));
        var unsupplied=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction with {Connections=new(Supply(plate.Id,gate.Id))},new(1,1));
        Assert.False(TickControlComposition.Compose(unsupplied.SupplyGraph,new([ElectricalEnable.Enabled]),_=>true, PlacedParts.InitialElectrical(unsupplied), PlacedParts.InitialStores(unsupplied)).Supplied(0));
        var ungated=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1),WorkshopCadenceSettings.Default(),new(battery,plate),Connections:new(Supply(battery.Id,plate.Id))),new(1,1));
        Assert.Empty(TickControlComposition.Compose(ungated.SupplyGraph,new([ElectricalEnable.Enabled]),_=>true, PlacedParts.InitialElectrical(ungated), PlacedParts.InitialStores(ungated)).DriveSources);
        Assert.Equal(plate.Id,Assert.Single(ungated.ContactLoadSensors.ToArray()).Frame);
    }

    [Fact]
    public void SceneAdmissionRejectsMalformedGraphNodesAndEdges()
    {
        var gate=Gate(1);var battery=Battery(2,ElectricalEnable.Enabled);
        var scene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1),WorkshopCadenceSettings.Default(),new(gate,battery)),new(1,1));
        CompiledSupplyGraph Admit(SupplyNodeDeclaration[] nodes,params SupplyEdge[] edges)=>new(nodes,edges,
            scene.Electrical.Sources,scene.Prismatics,scene.PrismaticDrives,scene.Revolutes,scene.RevoluteDrives,[],[]);
        var source=new SupplyNodeDeclaration(new(1),battery.Id,SupplyNodeKind.Source,scene.Electrical.Sources[0].Id);
        var consumer=new SupplyNodeDeclaration(new(2),gate.Id,SupplyNodeKind.Consumer,Consumers:[SupplyConsumer.Prismatic(scene.Prismatics[0].Id)]);
        Assert.Equal(2,Admit([source,consumer],new SupplyEdge(new(1),new(2),CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn)).Nodes.Length);
        Assert.Throws<ArgumentException>(()=>Admit([source with {Kind=(SupplyNodeKind)99}]));
        Assert.Throws<ArgumentException>(()=>Admit([source with {Source=default}]));
        Assert.Throws<ArgumentException>(()=>Admit([source,source]));
        Assert.Throws<ArgumentException>(()=>Admit([consumer with {Consumers=[SupplyConsumer.Prismatic(new(999))]}]));
        // A consumer names its joint with its drive kind's own identity type: a revolute consumer carrying the gate prismatic's identity
        // value names no revolute and is refused. (An undefined kind cannot be constructed; the wire decode refuses one.)
        Assert.Throws<ArgumentException>(()=>Admit([consumer with {Consumers=[SupplyConsumer.Revolute(new(scene.Prismatics[0].Id.Value))]}]));
        Assert.Throws<ArgumentException>(()=>Admit([new(new(3),battery.Id,SupplyNodeKind.Contact)]));
        // An edge the node kinds do not connect, a duplicate edge and an edge to an unknown node are the typed invalid connection.
        Assert.Equal(SupplyTopologyRefusal.InvalidConnection, Assert.Throws<SupplyTopologyException>(()=>Admit([source,consumer],new SupplyEdge(new(2),new(1),CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn))).Reason);
        Assert.Equal(SupplyTopologyRefusal.InvalidConnection, Assert.Throws<SupplyTopologyException>(()=>Admit([source,consumer],new SupplyEdge(new(1),new(2),CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn),new(new(1),new(2),CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn))).Reason);
        Assert.Equal(SupplyTopologyRefusal.InvalidConnection, Assert.Throws<SupplyTopologyException>(()=>Admit([source,consumer],new SupplyEdge(new(1),new(999),CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn))).Reason);
    }

    [Fact]
    public void WorkbenchCapacity_ValidatesPoweredGateFootprint()
    {
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 0, 0, 0, 0, 0, 1);
        IWorkshopInstance[] instances = [gate];
        new WorkshopInstances([.. instances]).Validate(RuntimeTestServices.Bundle);

        // Story 9R.5b: the compiled scene is the footprint authority; the workbench plane adds one static body and collider.
        var world = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(gate)), new(1, 2)).World;
        Assert.Equal(2 + 1, world.Bodies);
        Assert.Equal(1, world.Dynamic);
        Assert.Equal(9 + 1, world.Colliders); // the frame's 8 (with the socket and indicator spheres) and the blade's 1, plus the plane
        Assert.Equal(0, world.Triggers);
        Assert.Equal(0, world.ContactWorks);
        Assert.Equal(0, world.ElectricalSources);
        Assert.Equal(1, world.Prismatics);
    }
}
