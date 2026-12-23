using CuriousContraptions.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class PressurePlateTests(NativeSceneFixture godot)
{
    [Fact]
    public void PartRegistry_DiscoversPressurePlateDefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("pressure_plate")));
        var def = registry.Definitions[new PartId("pressure_plate")];
        Assert.Equal(new PartId("pressure_plate"), def.PartId);
        Assert.Equal("pressure_plate", def.Id);
        Assert.Equal("Pressure plate", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Control, def.Category);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("pressure_plate"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("pressure_plate"), part.PartId);
            Assert.Equal(1.5f, part.PickRadius);

            var visual = part.FindChild("Visual", recursive: false) as Node3D;
            Assert.NotNull(visual);
            Assert.NotNull(visual.FindChild("Visual_Base", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Top", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_PowerIn", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_Supply", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Ring", recursive: false));
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void PressurePlateScene_ExtractsBaseTopAndSocketCollidersAndThreePortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/PressurePlate/pressure_plate.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            // The base, the sensing top (collider 1, which the contact load names), then the three sockets that stand proud of the
            // base (visible = solid), each at its port.
            Assert.Equal(10, colliders.Count);

            var baseCol = colliders[0];
            Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, baseCol.ShapeKind);
            Assert.Equal(new MetreVector(1.1f, 0.1f, 1.1f), baseCol.HalfExtents);
            Assert.Equal(0f, baseCol.LocalPose.Translation.X);
            Assert.Equal(-0.12f, baseCol.LocalPose.Translation.Y);
            Assert.Equal(0f, baseCol.LocalPose.Translation.Z);

            var topCol = colliders[1];
            Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, topCol.ShapeKind);
            Assert.Equal(new MetreVector(0.9f, 0.05f, 0.9f), topCol.HalfExtents);
            Assert.Equal(0f, topCol.LocalPose.Translation.X);
            Assert.Equal(0.03f, topCol.LocalPose.Translation.Y);
            Assert.Equal(0f, topCol.LocalPose.Translation.Z);

            TestBundle.AssertCollider(colliders[2], Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(-1.18f, -0.08f, 0f));
            TestBundle.AssertCollider(colliders[8], Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(1.18f, -0.08f, 0f));
            TestBundle.AssertCollider(colliders[9], Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(0f, -0.08f, 1.18f));

            Assert.Equal(3, ports.Count);
            Assert.Equal(new Godot.Vector3(-1.18f, -0.08f, 0), ports["PowerIn"].Position);
            Assert.Equal(new Godot.Vector3(1.18f, -0.08f, 0), ports["Supply"].Position);
            // Story 9R.5 D3: the level ActivationOut sits on the +Z edge, level with the ±X supply sockets.
            Assert.Equal(new Godot.Vector3(0, -0.08f, 1.18f), ports["ActivationOut"].Position);
            var socket = (MeshInstance3D)instance.FindChild("Visual", recursive: false)!.FindChild("Visual_Socket_ActivationOut", recursive: false)!;
            Assert.Equal(new Godot.Vector3(0, -0.08f, 1.18f), socket.Position);
            var sphere = Assert.IsType<SphereMesh>(socket.Mesh);
            Assert.Equal(.075f, sphere.Radius);
            Assert.Equal(new Color("#e8b764").ToHtml(false), ((StandardMaterial3D)sphere.Material).AlbedoColor.ToHtml(false));
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void Ports_DeclarePowerInALevelActivationOutAndSupply()
    {
        // Story 9R.5 D4: ActivationOut (a level) is listed before Supply, as on the latch, so the drawer keeps the Supply row.
        Assert.Equal(
            [new WorkshopPort(new PortId("PowerIn"), PortRole.PowerIn, new("PowerIn"), WorkshopConnectionDomain.Electrical, WorkshopPortDirection.Input, null, new(-1.18f, -.08f, 0f)),
             new WorkshopPort(new PortId("ActivationOut"), PortRole.ActivationOut, new("ActivationOut"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Output, WorkshopSignalKind.Level, new(0f, -.08f, 1.18f)),
             new WorkshopPort(new PortId("Supply"), PortRole.Supply, new("Supply"), WorkshopConnectionDomain.Electrical, WorkshopPortDirection.Output, null, new(1.18f, -.08f, 0f))],
            DeclaredPorts.Current.Of(new PartId("pressure_plate")).ToArray());
        Assert.Equal(new Vector3(-1.18f, -0.08f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("pressure_plate"), new PortId("PowerIn")));
        Assert.Equal(new Vector3(1.18f, -0.08f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("pressure_plate"), new PortId("Supply")));
        Assert.Equal(new Vector3(0f, -0.08f, 1.18f), DeclaredPorts.Current.LocalPosition(new PartId("pressure_plate"), new PortId("ActivationOut")));
    }

    [Fact]
    public void Connections_AcceptsElectricalAndRejectsActivation()
    {
        var plate = PlacedParts.Plate(new(1), 0, 0, 0, .5f);
        var battery = PlacedParts.Battery(new(2), 2, 0, 0);
        var switchPart = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(3), -2, 0, 0, 0, 0, 0, 1);

        var instances = new WorkshopInstances(plate, battery, switchPart);

        // Valid electrical connection from battery Supply to plate PowerIn
        var validConn = new WorkshopConnection(battery.Id, new PortId("Supply"), plate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var validConnections = new WorkshopConnections(validConn);
        validConnections.Validate(RuntimeTestServices.Core.Supply, instances);

        // Invalid: Activation connection to plate PowerIn must be rejected
        var invalidConn = new WorkshopConnection(switchPart.Id, new PortId("ActivationOut"), plate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Activation);
        var invalidConnections = new WorkshopConnections(invalidConn);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => invalidConnections.Validate(RuntimeTestServices.Core.Supply, instances));
    }

    // Decision (h): the declared minimum_mass admits [0.1, 16] kg inclusively; the next f32 beyond either end, a non-finite or a
    // negative value is refused by the generic instance's own parameter validation (no clamp, no default).
    [Fact]
    public void TheMinimumMassIsAdmittedInclusivelyFromATenthToSixteenKilograms()
    {
        foreach (var admitted in new[] { .1f, .5f, 16f }) PlacedParts.Plate(new(1), 0, 1, 0, (float)(admitted));
        foreach (var refused in new[] { MathF.BitDecrement(.1f), .05f, MathF.BitIncrement(16f), 16.1f, -1f, float.NaN, float.PositiveInfinity })
            Assert.Throws<ArgumentException>(() => PlacedParts.Plate(new(1), 0, 1, 0, (float)(refused)));
    }

    // ---- Story 9R.4: the compiled contact-load row and ContactLoadSensorTracker (D1, D4) ----
    private static readonly Vector3 Up = Vector3.UnitY;
    /// <summary>CAT-052 §2: the contact distance d (the x margin and largest resting gap), the z margin and the alignment.</summary>
    private const float ContactDistance = .0001f, DepthMargin = 1e-6f, Alignment = 1f - 1e-6f;
    private static ContactLoadSensorDeclaration Row(float minimum = .5f) => new(new(1), new(10), new(11),
        -.9f - ContactDistance, .9f + ContactDistance, -.9f - DepthMargin, .9f + DepthMargin, Up, Alignment, ContactDistance, minimum, [new(11)]);
    /// <summary>A resting contact on the row's face (frame 10, collider 11) at local (x, 0.08, z), gap −0.00027 m as the engine reports.</summary>
    private static ContactPointRecord On(ulong body, float mass, float x = 0, float z = 0, float gap = -.00027f, ulong collider = 11,
        Vector3? normal = null, bool pressed = false) => new(new(10), new(collider), new(body), mass, new(x, .08f, z), normal ?? Up, gap, pressed);
    private static float Measure(ContactLoadSensorDeclaration row, params ContactPointRecord[] contacts) =>
        ContactLoadSensorTracker.Measure(row, Vector3.Zero, Quaternion.Identity, contacts, new GpuBodyId[contacts.Length]);

    [Fact]
    public void ContactLoadSensorDeclaration_KeepsItsF32ValuesAndRejectsInvalidRows()
    {
        var row = Row(.3f);
        row.Validate();
        // D1: the f32 row keeps CAT-052's alignment (1 − 10⁻⁶, which a half-precision lane rounds to 1) and a non-dyadic minimum exactly.
        Assert.NotEqual(1f, row.MinimumAlignment);
        Assert.Equal(1f - 1e-6f, row.MinimumAlignment);
        Assert.Equal(.3f, row.MinimumMass);

        Assert.Throws<ArgumentException>(() => (row with { Id = default }).Validate());
        Assert.Throws<ArgumentException>(() => (row with { Frame = default }).Validate());
        Assert.Throws<ArgumentException>(() => (row with { Region = default }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumX = row.MaximumX }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MaximumZ = float.NaN }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { LocalNormal = new(0, 2, 0) }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumAlignment = 0 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumAlignment = 1.5f }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumAlignment = float.NaN }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MaximumGap = -1e-6f }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MaximumGap = float.PositiveInfinity }).Validate());
        // No default threshold stands in for a missing or zero value.
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumMass = 0 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumMass = -1 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumMass = float.NaN }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (row with { MinimumMass = float.PositiveInfinity }).Validate());
    }

    [Fact]
    public void ContactLoadPhase_IsTheInclusiveF32Comparison()
    {
        var row = Row(1f);
        Assert.Equal(ContactLoadPhase.Empty, row.PhaseOf(0));
        Assert.Equal(ContactLoadPhase.Underweight, row.PhaseOf(MathF.BitDecrement(1f)));
        Assert.Equal(ContactLoadPhase.Loaded, row.PhaseOf(1f)); // exactly at the minimum (inclusive ≥)
        Assert.Equal(ContactLoadPhase.Underweight, Row(MathF.BitIncrement(1f)).PhaseOf(1f)); // the next f32 above stays Underweight
    }

    [Fact]
    public void ContactLoadSensorTracker_CountsEachBodyOnceAndSumsBodies()
    {
        var domino = .4f;
        Assert.Equal(0f, Measure(Row()));
        Assert.Equal(domino, Measure(Row(), On(20, domino, -.2f, -.3f), On(20, domino, .2f, -.3f), On(20, domino, .2f, .3f), On(20, domino, -.2f, .3f)));
        Assert.Equal(ContactLoadPhase.Underweight, Row().PhaseOf(Measure(Row(), On(20, domino, -.2f), On(20, domino, .2f))));
        Assert.Equal(2 * domino, Measure(Row(), On(20, domino, -.4f), On(21, domino, .4f)));
        Assert.Equal(ContactLoadPhase.Loaded, Row().PhaseOf(Measure(Row(), On(20, domino, -.4f), On(21, domino, .4f))));
    }

    [Fact]
    public void ContactLoadSensorTracker_CountsOnlyRestingContactsOnTheFace()
    {
        var row = Row();
        Assert.Equal(1f, Measure(row, On(22, 1)));
        Assert.Equal(1f, Measure(row, On(22, 1, gap: ContactDistance))); // gap = d still rests
        // Lifted: a ball held 0.002 m above the face is a speculative contact, not a load (coordinator item 3).
        Assert.Equal(0f, Measure(row, On(22, 1, gap: .002f)));
        Assert.Equal(0f, Measure(row, On(22, 1, gap: MathF.BitIncrement(ContactDistance))));
        // Pressed: the same lifted contact that carried normal impulse this substep (a bounce stopped from the speculative gap)
        // presses the face; the alignment, footprint and face rules still apply to it.
        Assert.Equal(1f, Measure(row, On(22, 1, gap: .002f, pressed: true)));
        Assert.Equal(0f, Measure(row, On(22, 1, gap: .002f, normal: Vector3.UnitX, pressed: true)));
        Assert.Equal(0f, Measure(row, On(22, 1, gap: .002f, x: .9f + 2 * ContactDistance, pressed: true)));
        Assert.Equal(0f, Measure(row, On(22, 1, x: .9f + 2 * ContactDistance)));  // outside x
        Assert.Equal(0f, Measure(row, On(22, 1, z: .9f + 2e-6f)));                                         // outside z
        Assert.Equal(0f, Measure(row, On(22, 1, normal: Vector3.UnitX)));                                   // side
        Assert.Equal(0f, Measure(row, On(22, 1, normal: -Up)));                                             // underside
        Assert.Equal(0f, Measure(row, On(22, 1, normal: Vector3.Normalize(new(.01f, 1, 0)))));            // below 1 − 10⁻⁶
        Assert.Equal(0f, Measure(row, On(22, 1, collider: 12)));                                            // the base, not the face
        Assert.Equal(0f, Measure(row, On(22, 0)));                                                          // a static other
        Assert.Equal(0f, Measure(row, new ContactPointRecord(new(30), new(11), new(22), 1, new(0, .08f, 0), Up, 0, false))); // another frame
    }

    [Fact]
    public void ContactLoadSensorTracker_TransformsARotatedFrame()
    {
        var position = new Vector3(5, 2, -3);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6); // CAT-052 P12: a 30° plate
        var point = position + Vector3.Transform(new Vector3(.4f, .08f, 0), rotation);
        var contact = new ContactPointRecord(new(10), new(11), new(22), 4, point, Vector3.Transform(Up, rotation), -.0002f, false);
        Assert.Equal(4f, ContactLoadSensorTracker.Measure(Row(), position, rotation, [contact], new GpuBodyId[1]));
        Assert.Equal(0f, ContactLoadSensorTracker.Measure(Row(), position, Quaternion.Identity, [contact], new GpuBodyId[1]));
    }

    [Fact]
    public void ContactLoadSensorTracker_RequiresOneScratchSlotPerContact() =>
        Assert.Throws<ArgumentException>(() => ContactLoadSensorTracker.Measure(Row(), Vector3.Zero, Quaternion.Identity,
            [On(20, 1), On(21, 1)], new GpuBodyId[1]));

    [Fact]
    public void ContactLoadSensorTracker_MeasuresWithoutAllocating()
    {
        ContactPointRecord[] contacts = [On(20, 1, -.4f), On(20, 1, -.3f), On(21, 1, .4f)];
        var scratch = new GpuBodyId[contacts.Length];
        var row = Row();
        ContactLoadSensorTracker.Measure(row, Vector3.Zero, Quaternion.Identity, contacts, scratch);
        Assert.Equal(0L, ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
        {
            for (var i = 0; i < 1000; i++) ContactLoadSensorTracker.Measure(row, Vector3.Zero, Quaternion.Identity, contacts, scratch);
        }));
    }

    // AC1/AC2: each plate compiles its own row from its instance (CAT-052 §2) and its supplied contact is a Switched route.
    [Fact]
    public void PhysicsCompiler_EmitsEachPlatesOwnRowAndASwitchedRouteThroughIt()
    {
        var battery = PlacedParts.Battery(new(1), -2, 0, 0);
        var plate = PlacedParts.Plate(new(2), 0, 0, 0, .5f);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(3), 2, 0, 0, 0, 0, 0, 1);
        var heavy = PlacedParts.Plate(new(4), 0, 0, 4, 2f);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new([battery, plate, gate, heavy]), Connections: new([Supply(battery.Id, plate.Id), Supply(plate.Id, gate.Id)])), new(1, 1));

        Assert.Equal(10, scene.Colliders.ToArray().Count(c => c.Body == plate.Id));
        var rows = scene.ContactLoadSensors.ToArray();
        Assert.Equal(2, rows.Length);
        foreach (var (instance, minimum, row) in new[] { (plate, .5f, rows.Single(r => r.Frame == plate.Id)), (heavy, 2f, rows.Single(r => r.Frame == heavy.Id)) })
        {
            Assert.Equal(new WorkshopInstances(battery, plate, gate, heavy).Identities[instance.Id].Signals[new("signal")].ContactLoad, row.Id);
            var face = scene.Colliders.ToArray().Single(c => c.Id == row.Region);
            Assert.Equal((instance.Id, .03f, new MetreVector(.9f, .05f, .9f)), (face.Body, face.Pose.Translation.Y, face.HalfExtents));
            Assert.Equal((-.9001f, .9001f, -.900001f, .900001f), (row.MinimumX, row.MaximumX, row.MinimumZ, row.MaximumZ));
            Assert.Equal((Up, 1f - 1e-6f, .0001f), (row.LocalNormal, row.MinimumAlignment, row.MaximumGap));
            Assert.Equal(minimum, row.MinimumMass);
        }
        Assert.Contains(scene.SupplyGraph.Nodes.ToArray(),node=>node.Owner==plate.Id && node.Kind==SupplyNodeKind.Contact);
        Assert.Equal(battery.Id,scene.Electrical.Sources[0].Owner);
        Assert.Equal(gate.Id,scene.Prismatics[0].BodyA);
        // The deleted drag encoding: the blade declares no drag whatever feeds it.
        Assert.Equal(0f, scene.Bodies.ToArray().Single(b => b.Id == scene.Prismatics.ToArray().Single(joint => joint.BodyA == gate.Id).BodyB).LinearDrag.Value);
    }

    [Fact]
    public void PhysicsAbi_AdmitsEachRowAsF32WithAnEmptyCommittedState()
    {
        var plate = PlacedParts.Plate(new(2), 0, 0, 0, .3f);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new([plate])), new(1, 1));
        var world = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        Assert.Equal(1, PhysicsGpuAbi.ReadContactLoadCount(world));
        var declaration = PhysicsGpuAbi.ReadContactLoadDeclaration(world, 0);
        Assert.Equal(scene.ContactLoadSensors[0].SupportingColliders.ToArray(), declaration.SupportingColliders.ToArray());
        Assert.Equal(scene.ContactLoadSensors[0] with { SupportingColliders = declaration.SupportingColliders }, declaration);
        var read = PhysicsGpuAbi.ReadContactLoadSensor(world, 0);
        Assert.Equal((ContactLoadPhase.Empty, 0f, plate.Id), (read.Phase, read.MeasuredMass, read.Frame));
        // Story 9R.5b: the contact-load table is exactly its population, directly before the colliders.
        var layout = PhysicsGpuAbi.Layout(world);
        Assert.Equal(1, layout.ContactLoads);
        Assert.Equal(layout.CollidersOffset, layout.ContactLoadsOffset + PhysicsGpuAbi.ContactLoadSensorBytes);
        // A committed phase that disagrees with its f32 mass is rejected.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(world.AsSpan(layout.ContactLoadOffset(0) + PhysicsGpuAbi.ContactLoadPhaseOffset),
            (uint)ContactLoadPhase.Loaded);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadContactLoadSensor(world, 0));
    }

    private static WorkshopConnection Supply(GpuBodyId source, GpuBodyId target) =>
        new(source, new PortId("Supply"), target, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);

    // The Construct command round-trips a plate as its generic instance: id, pose, lock and minimum_mass bit for bit.
    [Theory]
    [InlineData(3.5f, false)]
    [InlineData(4.25f, true)]
    public void TheCommandWireRoundTripsAPlateAsItsGenericInstance(float minimumMass, bool locked)
    {
        var plate = PlacedParts.Plate(new(10), .1f, .2f, -.3f, (float)(minimumMass), locked: locked);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new([plate]));
        var cmd = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(0), new(1), CompiledSceneFixture.Compile(construction), Session: new(1, 2), Cadence: new(1), Projection: new(1));
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(cmd)).Scene!;
        var sensor = Assert.Single(decoded.Physics.ContactLoadSensors.ToArray());
        Assert.Equal(plate.Id, sensor.Frame);
        Assert.Equal(minimumMass, sensor.MinimumMass);
        var authored = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new WorkshopSavedConstruction(construction, new(11))));
        Assert.Equal(plate, Assert.Single(authored.Construction.Instances));
    }

    [Fact]
    public void ConstructionValidationAndCompilerPreservePressurePlateFootprint()
    {
        var plate = PlacedParts.Plate(new(1), 0, 0, 0, .5f);
        IWorkshopInstance[] instances = [plate];
        new WorkshopInstances([.. instances]).Validate(RuntimeTestServices.Bundle);

        // Story 9R.5b: the compiled scene is the footprint authority; the workbench plane adds one static body and collider.
        var world = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(plate)), new(1, 2)).World;
        Assert.Equal(1 + 1, world.Bodies);
        Assert.Equal(0, world.Dynamic);
        Assert.Equal(10 + 1, world.Colliders);
        Assert.Equal(0, world.Triggers);
        Assert.Equal(0, world.ContactWorks);
        Assert.Equal(0, world.ElectricalSources);
        Assert.Equal(0, world.Prismatics);
        Assert.Equal(1, world.ContactLoads);
    }

    // ---- Story 9R.4: the live path ----
    // These benches run the production WorkshopSimulation over the worker's own transport (WorkshopIntegrationHarness.ObservePhases):
    // compiler → WorkshopPhysicsEngine (ContactLoadSensorTracker on each plate's own compiled row) → WorkshopGpuDevice →
    // ActivationNetwork (the plate's committed ContactLoadSource level) → that gate's own switched supply route. No tick input is
    // set by hand: the only player input is the authored construction.
    private const double GateHeight = 3;
    private const float ClosedTravel = .2f, OpenTravel = 1.3f;
    private const int Ticks = 3 * 120;
    private static readonly double PlateY = (double)WorkshopConstruction.WorkbenchSurface.Value + .22; // base bottom on the bench
    private static readonly double Face = PlateY + .08;

    private static WorkshopGenericInstance Gate(ulong id, double z) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(id), 0, (float)(GateHeight), (float)(z), 0, 0, 0, 1);
    private static WorkshopGenericInstance Battery(ulong id, double z) =>
        PlacedParts.Battery(new(id), 3, (float)(GateHeight), (float)(z), enabled: ElectricalEnable.Enabled);
    private static IWorkshopInstance Plate(ulong id, double x, double z, float minimum) =>
        PlacedParts.Plate(new(id), (float)(x), (float)(PlateY), (float)(z), (float)(minimum));
    private static WorkshopGenericInstance BallOn(ulong id, double x, double z) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(id), (float)(x), (float)(Face + .35), (float)(z), 0, 0, 0, 1);
    private static IWorkshopInstance StandingOn(ulong id, double x, double z) => PlacedParts.Domino(new(id), (float)(x), (float)(Face + .574), (float)(z), 0, 0, 0, 1);
    /// <summary>A Domino lying on its broad face (1.1 m along x, 0.65 m along z, 0.25 m tall) with its underside at <paramref name="under"/>.</summary>
    private static IWorkshopInstance FlatOn(ulong id, double x, double under, double z) =>
        PlacedParts.Domino(new(id), (float)(x), (float)(under + .15), (float)(z), 0, 0, (float)(Math.Sqrt(.5)), (float)(Math.Sqrt(.5)));
    private static WorkshopConnection[] Circuit(WorkshopGenericInstance battery, IWorkshopInstance plate, WorkshopGenericInstance gate) =>
        [Supply(battery.Id, plate.Id), Supply(plate.Id, gate.Id)];
    private static WorkshopConstruction Bench(IWorkshopInstance[] instances, params WorkshopConnection[] connections) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances), Connections: new(connections));
    private static async Task<List<WorkshopRead>> RunBench(WorkshopConstruction construction, int ticks = Ticks) =>
        (await WorkshopIntegrationHarness.ObservePhases(construction, ([], ticks)))[0];

    private static float Travel(WorkshopRead read, WorkshopGenericInstance gate)
    {
        return read.Presentation.Actuators.ToArray().Single(row => row.Owner == gate.Id).Coordinate;
    }
    /// <summary>The plate's committed contact (its ContactLoadSource level): closed exactly while the committed phase is Loaded.</summary>
    private static bool ContactClosed(WorkshopRead read, IWorkshopInstance plate)
    {
        for (var i = 0; i < read.Activations.Count; i++)
            if (read.Activations[i].Owner == plate.Id) return read.Activations[i].Phase == ActivationPhase.Latched;
        throw new InvalidOperationException($"Plate {plate.Id.Value} commits no contact-load level.");
    }
    private static void AssertGateClosedThroughout(List<WorkshopRead> reads, IWorkshopInstance plate, WorkshopGenericInstance gate, string label) =>
        Assert.All(reads, read => Assert.True(!ContactClosed(read, plate) && Travel(read, gate) < ClosedTravel,
            $"{label}: contact {ContactClosed(read, plate)}, travel {Travel(read, gate)} at tick {read.Tick.Value}"));
    private static void AssertGateOpened(List<WorkshopRead> reads, IWorkshopInstance plate, WorkshopGenericInstance gate, string label) =>
        Assert.True(ContactClosed(reads[^1], plate) && Travel(reads[^1], gate) > OpenTravel,
            $"{label}: contact {ContactClosed(reads[^1], plate)}, travel {Travel(reads[^1], gate)}");

    // Matrix rows Loaded, Exactly at minimum, Instance threshold (1 ball then 2 balls side by side at 2.0 kg) and the f32 boundary:
    // the instance minimum_mass, compared inclusively in f32 before any rounding, decides the plate's own gate.
    [Theory]
    [InlineData(.5f, 1, true)]
    [InlineData(1f, 1, true)]          // a 1 kg Basketball exactly at the minimum (inclusive ≥)
    [InlineData(2f, 1, false)]         // the instance's 2.0 kg, not a default, governs
    [InlineData(2f, 2, true)]          // two Basketballs side by side sum to 2 kg
    public async Task TheInstanceMinimumMassDecidesItsOwnGate(float minimum, int balls, bool opens)
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, minimum);
        IWorkshopInstance[] load = balls == 1 ? [BallOn(4, -4, 0)] : [BallOn(4, -4.4, 0), BallOn(5, -3.6, 0)];
        var bench = Bench([gate, battery, plate, .. load], Circuit(battery, plate, gate));
        if (minimum == 2f)
        {
            // AC7 (Murdoch-10 B1): the non-default 2.0 kg is saved and loaded through the real save codec, reloads bit for bit,
            // and the reloaded construction is what runs.
            var reloaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new WorkshopSavedConstruction(bench, new(7)))).Construction;
            var reloadedRow = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, reloaded, new(1, 2)).ContactLoadSensors.ToArray());
            Assert.Equal((plate.Id, BitConverter.SingleToUInt32Bits(2f)), (reloadedRow.Frame, BitConverter.SingleToUInt32Bits(reloadedRow.MinimumMass)));
            bench = reloaded;
        }
        var reads = await RunBench(bench);
        if (opens) AssertGateOpened(reads, plate, gate, $"{balls} ball(s) at {minimum} kg");
        else AssertGateClosedThroughout(reads, plate, gate, $"{balls} ball(s) at {minimum} kg");
    }

    /// <summary>elements-visible-solid-sweep: the three socket colliders, appended after the top, leave the plate's activation
    /// unchanged. The compiled contact-load row's face is still the top (collider 1: a box at y 0.03, half 0.9 × 0.05 × 0.9), the
    /// plate compiles its three socket spheres, and a 1 kg Basketball on the sensing top of a 0.5 kg plate opens its gate.</summary>
    [Fact]
    public async Task TheSocketCollidersLeaveTheSensingTopAndItsActivationUnchanged()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, .5f);
        var bench = Bench([gate, battery, plate, BallOn(4, -4, 0)], Circuit(battery, plate, gate));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2));
        var face = scene.Colliders.ToArray().Single(collider => collider.Id == Assert.Single(scene.ContactLoadSensors.ToArray()).Region);
        Assert.Equal((Abstractions.ColliderShapeKind.Box, new MetreVector(0f, .03f, 0f), new MetreVector(.9f, .05f, .9f)),
            (face.Shape, face.Pose.Translation, face.HalfExtents));
        Assert.Equal(3, scene.Colliders.ToArray().Count(collider => collider.Body == plate.Id && collider.Shape == Abstractions.ColliderShapeKind.Sphere && collider.Radius.Value == .075f));
        AssertGateOpened(await RunBench(bench), plate, gate, "a 1 kg ball on the sensing top beside the socket colliders");
    }

    [Fact]
    public async Task AMinimumOneF32AboveTheBodyMassStaysUnderweight()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, MathF.BitIncrement(1f));
        var reads = await RunBench(Bench([gate, battery, plate, BallOn(4, -4, 0)], Circuit(battery, plate, gate)));
        AssertGateClosedThroughout(reads, plate, gate, "1 kg on a minimum one f32 above 1 kg");
    }

    // Matrix rows Underweight and Sum: a resting Domino counts (the region is the face's upward normal and the contact gap,
    // not a y band a resting box straddles); one 0.4 kg Domino is Underweight at 0.5 kg, two sum to Loaded.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task OneDominoIsUnderweightAndTwoDominoesSum(int dominoes, bool opens)
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, .5f);
        IWorkshopInstance[] load = dominoes == 1 ? [StandingOn(4, -4, 0)] : [StandingOn(4, -4.6, 0), StandingOn(5, -3.4, 0)];
        var reads = await RunBench(Bench([gate, battery, plate, .. load], Circuit(battery, plate, gate)));
        if (opens) AssertGateOpened(reads, plate, gate, $"{dominoes} domino(es)");
        else AssertGateClosedThroughout(reads, plate, gate, $"{dominoes} domino(es)");
    }

    // Matrix row Stacked: only a body in direct contact with the face counts. Two 0.4 kg Dominoes stacked flat read 0.4 kg.
    [Fact]
    public async Task OnlyDirectContactCountsForAStack()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, .5f);
        var reads = await RunBench(Bench([gate, battery, plate, FlatOn(4, -4, Face, 0), FlatOn(5, -4, Face + .312, 0)],
            Circuit(battery, plate, gate)));
        AssertGateClosedThroughout(reads, plate, gate, "two stacked dominoes");
    }

    // Matrix row Two plates (negative control for cross-talk): loading P1 opens only G1.
    [Fact]
    public async Task TwoPlatesSwitchOnlyTheirOwnGates()
    {
        var gate1 = Gate(1, -3); var battery1 = Battery(2, -3); var plate1 = Plate(3, -4, -3, .5f);
        var gate2 = Gate(4, 3); var battery2 = Battery(5, 3); var plate2 = Plate(6, -4, 3, .5f);
        var reads = await RunBench(Bench([gate1, battery1, plate1, gate2, battery2, plate2, BallOn(7, -4, -3)],
            [.. Circuit(battery1, plate1, gate1), .. Circuit(battery2, plate2, gate2)]));
        AssertGateOpened(reads, plate1, gate1, "loaded P1");
        AssertGateClosedThroughout(reads, plate2, gate2, "empty P2");
    }

    // Matrix row Bridge: one flat Domino resting across two adjacent plates is in direct contact with both faces, so each plate
    // counts its full 0.4 kg against its own 0.1 kg minimum and both gates open.
    [Fact]
    public async Task ABoxBridgingTwoPlatesLoadsBoth()
    {
        var gate1 = Gate(1, -3); var battery1 = Battery(2, -3); var plate1 = Plate(3, -5.1, 0, .1f);
        var gate2 = Gate(4, 3); var battery2 = Battery(5, 3); var plate2 = Plate(6, -2.9, 0, .1f);
        var reads = await RunBench(Bench([gate1, battery1, plate1, gate2, battery2, plate2, FlatOn(7, -4, Face, 0)],
            [.. Circuit(battery1, plate1, gate1), .. Circuit(battery2, plate2, gate2)]));
        AssertGateOpened(reads, plate1, gate1, "bridged P1");
        AssertGateOpened(reads, plate2, gate2, "bridged P2");
    }

    // Matrix row Size impostor (negative control for size detection): a static box with the plate face's exact footprint and
    // pose but no plate declaration never switches a gate. A real 2.0 kg plate is wired to the gate beside it; the 1 kg ball
    // dropped on the impostor would have loaded the deleted 0.5 kg size-recognised plate.
    [Fact]
    public async Task ASizeImpostorNeverSwitchesAGate()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, 2f);
        // The former bend slat no longer exists: its true hollow wall overlaps
        // that old ball pose. A declared solid panel retains the intended static
        // support control, with the same 1.8 m footprint and top height as the face.
        const float height = .4f;
        var impostor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(4), -4, (float)(Face - height / 2), 3, 0, 0, 0, 1,
            new([new(new("width"), 1.8f), new(new("height"), height), new(new("thickness"), 1.8f)]));
        var reads = await RunBench(Bench([gate, battery, plate, impostor, BallOn(5, -4, 3)], Circuit(battery, plate, gate)));
        Assert.True(reads[^1].Bodies.TryGet(new(5), out var ball));
        Assert.InRange((ball.Body.Cell.Y + ball.Body.Local.Y) / 16f, Face + .34 - .00051, Face + .34 + .00001);
        AssertGateClosedThroughout(reads, plate, gate, "ball on the impostor");
    }

    // Matrix rows Removal and the rotated plate (CAT-052 P12): a Basketball dropped on a plate tilted 30° rests on the face, then
    // rolls off. Story 9R.5: the committed level is high on every qualifying tick and is held for 11 more; it is low from the 12th
    // tick after the last qualifying one. A Signal lamp on the plate's ActivationOut follows that same level on every tick.
    [Fact]
    public async Task ALoadRolledOffATiltedPlateReleasesItsLevelTwelveTicksAfterItsLastQualifyingTick()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0);
        var half = Math.PI / 12; // 30° about z
        const double plateHeight = 2;
        var plate = PlacedParts.Plate(new(3), -4, (float)(plateHeight), 0, .5f, 0, 0, (float)(Math.Sin(half)), (float)(Math.Cos(half)));
        var rotation = new System.Numerics.Quaternion(0, 0, (float)Math.Sin(half), (float)Math.Cos(half));
        // At local x=-.2 the ring centreline is .1 m away. Its y=.084,
        // tube .018 and the ball's .34 m sphere give the contact
        // height .084+sqrt((.34+.018)^2-.1^2)=.4278 m; .448 m clears it.
        var drop = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(-.2f, .08f + .368f, 0), rotation);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(4), (float)(-4 + drop.X), (float)(plateHeight + drop.Y), (float)(drop.Z), 0, 0, 0, 1);
        var lamp = LampAt(5);
        var reads = await RunBench(Bench([gate, battery, plate, ball, lamp], [.. Circuit(battery, plate, gate), Signal(plate.Id, lamp.Id)]), 4 * 120);
        int resting = 0, off = 0, held = 0, released = 0; ulong? lastQualifying = null;
        var touchedBefore = false; // a landing tick's substeps measure the approach before the solve closes the gap
        foreach (var read in reads)
        {
            var qualifying = Qualifying(read, plate);
            if (qualifying) lastQualifying = read.Tick.Value;
            Assert.Equal(ContactClosed(read, plate), Latched(read.Activations, lamp.Id));
            if (lastQualifying is { } last)
            {
                var n = read.Tick.Value - last;
                Assert.True(ContactClosed(read, plate) == n <= 11, $"tick {read.Tick.Value}: n = {n}, level {ContactClosed(read, plate)}");
                if (n is > 0 and <= 11) held++; else if (n >= 12) released++;
            }
            else Assert.False(ContactClosed(read, plate), $"no qualifying tick yet at {read.Tick.Value}");
            Assert.True(read.Bodies.TryGet(ball.Id, out var body));
            var world = new System.Numerics.Vector3((body.Body.Cell.X + body.Body.Local.X) / 16f, (body.Body.Cell.Y + body.Body.Local.Y) / 16f,
                (body.Body.Cell.Z + body.Body.Local.Z) / 16f) - new System.Numerics.Vector3(-4, (float)plateHeight, 0);
            var local = System.Numerics.Vector3.Transform(world, System.Numerics.Quaternion.Conjugate(rotation));
            var clearance = local.Y - .34f - .08f;
            var touching = MathF.Abs(clearance) < .002f && MathF.Abs(local.X) < .8f && MathF.Abs(local.Z) < .8f;
            if (touching && touchedBefore)
            {
                resting++;
                Assert.True(qualifying, $"resting on the face qualifies at tick {read.Tick.Value} (local {local})");
            }
            else if (MathF.Abs(local.X) > .9f + .34f || clearance > .05f)
            {
                off++;
                Assert.False(qualifying, $"off the face does not qualify at tick {read.Tick.Value} (local {local})");
            }
            touchedBefore = touching;
        }
        Assert.True(resting > 5 && off > 5, $"the ball rested ({resting} ticks) and then left ({off} ticks)");
        Assert.True(held >= 11 && released > 12, $"the level was held ({held} ticks) and then released ({released} ticks)");
        Assert.True(Travel(reads[^1], gate) < ClosedTravel, $"the gate closes after removal, travel {Travel(reads[^1], gate)}");
    }

    // D3 and the removal timing: the plate's level commits from the same tick's phase (tick N); the next Advance composes that gate's
    // route from it (tick N+1). Story 9R.5: release waits for the committed 12-tick hold.
    [Fact]
    public void TheContactLoadLevelFollowsEachTicksPhaseAndItsRouteReadsItNextTick()
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, .5f);
        var construction = Bench([gate, battery, plate], Circuit(battery, plate, gate));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        Assert.Equal(ActivationNodeKind.ContactLoadSource, Assert.Single(network.Nodes.ToArray(), node => node.Owner == plate.Id).Kind);
        var row = Assert.Single(scene.ContactLoadSensors.ToArray());
        var contact = network.Contacts.Single(c => c.Owner == plate.Id).Contact;
        var prismatic=Array.FindIndex(scene.Prismatics.ToArray(),joint=>joint.BodyA==gate.Id);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        ActivationCheckpoint Step(ulong tick, ContactLoadPhase phase, float mass) =>
            Submit(tick, new(row.Id, row.Frame, row.Region, mass, phase));
        ActivationCheckpoint Submit(ulong tick, ContactLoadSensorRead load) => ActivationTestTicks.Advance(
            network, scene, state, [], new(tick), [], contactLoads: [load]);
        var foreignRegion = scene.Colliders.ToArray().First(collider => collider.Body == gate.Id).Id;
        var loaded = new ContactLoadSensorRead(row.Id, row.Frame, row.Region, 1, ContactLoadPhase.Loaded);
        void Refuses(ulong tick, ContactLoadSensorRead invalid) => Assert.Equal("Activation cause differs from the declared contact-load row.",
            Assert.Throws<ArgumentException>(() => Submit(tick, invalid)).Message);
        bool Next(ActivationCheckpoint committed) => TickControlComposition.Compose(scene.SupplyGraph,
            new([ElectricalEnable.Enabled]), c => network.ContactClosed(committed.Activations, network.ClearTimers(), c), PlacedParts.InitialElectrical(scene),
            PlacedParts.InitialStores(scene)).Supplied(prismatic);
        ActivationLatch Level(ActivationCheckpoint committed)
        {
            for (var i = 0; i < committed.Activations.Count; i++) if (committed.Activations[i].Owner == plate.Id) return committed.Activations[i];
            throw new InvalidOperationException("no plate level");
        }

        state = Step(1, ContactLoadPhase.Underweight, .4f);
        Assert.False(network.ContactClosed(state.Activations, network.ClearTimers(), contact)); Assert.False(Next(state));
        Refuses(2, loaded with { Frame = gate.Id, Region = foreignRegion });
        Refuses(2, loaded with { Region = foreignRegion });
        state = Step(2, ContactLoadPhase.Loaded, 1);
        Assert.True(network.ContactClosed(state.Activations, network.ClearTimers(), contact)); Assert.True(Next(state));
        var onset = Level(state);
        Assert.Equal((ActivationOccurrenceKind.ContactLoad, row.Region, plate.Id), (onset.Kind, onset.Collider, onset.Body));
        const ulong lastLoaded = 3;
        var expiry = lastLoaded + HoldTicks;
        Refuses(lastLoaded, loaded with { Region = foreignRegion });
        state = Step(lastLoaded, ContactLoadPhase.Loaded, 1);
        Assert.Equal(onset, Level(state));
        Assert.Equal(expiry, Hold(state.Memory, state.Activations, plate).DueTick);
        for (var tick = lastLoaded + 1; tick < expiry; tick++)
        {
            state = Step(tick, ContactLoadPhase.Empty, 0);
            Assert.True(network.ContactClosed(state.Activations, network.ClearTimers(), contact), $"held at tick {tick}"); Assert.True(Next(state));
            Assert.Equal(onset, Level(state)); // the held level keeps its onset
        }
        Assert.Equal(expiry, Hold(state.Memory, state.Activations, plate).DueTick);
        Refuses(expiry, loaded with { Phase = ContactLoadPhase.Empty, MeasuredMass = 0, Frame = gate.Id });
        Refuses(expiry, loaded with { Phase = ContactLoadPhase.Underweight, MeasuredMass = .4f, Region = foreignRegion });
        Assert.Equal(onset, Level(state));
        Assert.True(Next(state));
        state = Step(expiry, ContactLoadPhase.Empty, 0);
        Assert.False(network.ContactClosed(state.Activations, network.ClearTimers(), contact)); Assert.False(Next(state));
        // A load present for one tick only is still held for the release hold; an Underweight tick does not qualify.
        state = Step(expiry + 1, ContactLoadPhase.Loaded, 1);
        Assert.True(Next(state));
        state = Step(expiry + 2, ContactLoadPhase.Underweight, .4f);
        Assert.True(network.ContactClosed(state.Activations, network.ClearTimers(), contact)); Assert.True(Next(state));
        // Every row must be read each tick: a missing read would silently freeze the gate.
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, state, [], new(expiry + 3), []));
    }

    // Owner decision, 20 Oct 2026: no activation-slot limit. A bench of 28 activation parts (13 plates, 5 counters, 5 clocks,
    // 5 latches; Build used to refuse the 9th) plus one Battery → last plate → gate circuit, the most the fixed physics tables
    // hold (33 bodies, 31 instances), compiles, runs, Resets exactly and survives Save/Load. Non-vacuous: the last plate's own gate
    // opens under its own load while every other plate stays Clear.
    private static WorkshopConstruction ActivationBench()
    {
        var instances = new List<IWorkshopInstance>();
        ulong id = 0;
        for (var i = 0; i < 13; i++) instances.Add(Plate(++id, -16 + 3 * (i % 7), -6 + 3 * (i / 7), .5f));
        for (var i = 0; i < 5; i++) instances.Add(PlacedParts.Counter(new(++id), (float)(-16 + 3 * i), 3, 6, 0, 0, 0, 1, 3));
        for (var i = 0; i < 5; i++) instances.Add(PlacedParts.Clock(new(++id), (float)(-16 + 3 * i), 3, 9, 0, 0, 0, 1, 1f));
        for (var i = 0; i < 5; i++) instances.Add(PlacedParts.Latch(new(++id), (float)(-16 + 3 * i), 3, 12, 0, 0, 0, 1));
        var last = instances[12];
        var gate = Gate(++id, -6); var battery = Battery(++id, -6);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(++id), (float)((last.Cell.X + (double)last.Local.X) / 16), (float)(Face + .35),
            (float)((last.Cell.Z + (double)last.Local.Z) / 16), 0, 0, 0, 1);
        instances.AddRange([gate, battery, ball]);
        return Bench([.. instances], Circuit(battery, last, gate));
    }



    [Fact]
    public async Task ABenchOfManyActivationPartsRunsResetsAndSavesWithNoActivationLimit()
    {
        var bench = ActivationBench();
        bench.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var nodes = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench).Nodes.ToArray();
        Assert.Equal(28, nodes.Length);
        Assert.Equal(13, nodes.Count(node => node.Kind == ActivationNodeKind.ContactLoadSource));
        Assert.Equal(13, WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2)).ContactLoadSensors.Length);
        var plates = bench.Instances.Where(instance => instance.PartId == new PartId("pressure_plate")).ToArray();
        var gate = bench.Instances.OfType<WorkshopGenericInstance>().Single(instance => instance.PartId == new PartId("powered_gate"));

        var (built, reads, reset, _) = await WorkshopIntegrationHarness.ObserveReset(bench, Ticks);
        AssertGateOpened(reads, plates[^1], gate, "the 13th plate under its own load");
        foreach (var plate in plates[..^1]) Assert.All(reads, read => Assert.False(ContactClosed(read, plate), $"plate {plate.Id.Value} stays Clear"));
        Assert.Equal(28, reads[^1].Activations.Count);
        // 10 Counter and Clock rows plus each plate's release-hold row (Story 9R.5 D6).
        Assert.True(reads[^1].Memory.Count == 10 + 13, $"counter, clock and plate memory rows: {reads[^1].Memory.Count}");
        // Reset restores the Build-mode committed state exactly (every field the 9R.1 snapshot compares; the world epoch is
        // a new identity by design).
        NoFixedCapacityTests.AssertSameState(built, reset, "Reset");

        // Save/Load through the real codec: the reloaded bench is identical and replays the same committed run.
        var saved = new WorkshopSavedConstruction(bench, new((ulong)bench.Instances.Count + 1));
        var reloaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(saved, reloaded);
        var (_, replay, _, _) = await WorkshopIntegrationHarness.ObserveReset(reloaded.Construction, Ticks);
        AssertGateOpened(replay, plates[^1], gate, "the loaded 13th plate under its own load");
        foreach (var plate in plates[..^1]) Assert.All(replay, read => Assert.False(ContactClosed(read, plate)));
    }

    // Matrix controls: a loaded plate with no battery supplies no route (gate closed, yet the plate still senses), and a plate
    // with no gate still compiles its row and commits its level.
    [Fact]
    public async Task ALoadedPlateWithoutSupplyLeavesItsGateClosed()
    {
        var gate = Gate(1, 0); var plate = Plate(3, -4, 0, .5f);
        var reads = await RunBench(Bench([gate, plate, BallOn(4, -4, 0)], Supply(plate.Id, gate.Id)));
        Assert.True(ContactClosed(reads[^1], plate), "the unsupplied plate still senses its load");
        Assert.All(reads, read => Assert.True(Travel(read, gate) < ClosedTravel, $"travel {Travel(read, gate)} at tick {read.Tick.Value}"));
    }

    [Fact]
    public async Task APlateWithNoGateStillCommitsItsLevel()
    {
        var plate = Plate(3, -4, 0, .5f);
        var reads = await RunBench(Bench([plate, BallOn(4, -4, 0)]), 120);
        Assert.False(ContactClosed(reads[0], plate), "Empty at admission");
        Assert.True(ContactClosed(reads[^1], plate), "Loaded once the ball rests");
    }

    // ---- Story 9R.5: the plate's level ActivationOut and its committed 0.1 s (12-tick) release hold ----
    private const int HoldTicks = 12; // ticks(0.1 s, 120 Hz); stated by the spec, not read back from the declaration under test
    private const string LevelRefusal = "A level output connects only to an input that admits a level.";
    private static IWorkshopInstance LampAt(ulong id, double z = 0) => PlacedParts.Lamp(new(id), 6, (float)(GateHeight), (float)(z), 0, 0, 0, 1);
    private static WorkshopConnection Signal(GpuBodyId source, GpuBodyId target, PortId input = default) =>
        new(source, new PortId("ActivationOut"), target, input == default ? new PortId("ActivationIn") : input, WorkshopConnectionDomain.Activation);
    private static bool Latched(PhysicsActivationRead values, GpuBodyId owner)
    {
        for (var i = 0; i < values.Count; i++) if (values[i].Owner == owner) return values[i].Phase == ActivationPhase.Latched;
        throw new InvalidOperationException($"No activation node for {owner.Value}.");
    }
    private static ActivationMemory Hold(PhysicsMemoryRead memory, PhysicsActivationRead activations, IWorkshopInstance plate)
    {
        for (var i = 0; i < memory.Count; i++) if (memory[i].Node == SignalTestNodes.Only(activations, plate.Id)) return memory[i];
        throw new InvalidOperationException($"Plate {plate.Id.Value} commits no release hold.");
    }
    /// <summary>A qualifying (Loaded) tick commits the level high with its release due exactly 12 ticks later.</summary>
    private static bool Qualifying(WorkshopRead read, IWorkshopInstance plate) =>
        ContactClosed(read, plate) && Hold(read.Memory, read.Activations, plate).DueTick == read.Tick.Value + HoldTicks;

    [Fact]
    public void APlateActivationOutLightsOnlyASignalLamp()
    {
        var plate = Plate(1, -4, 0, .5f); var lamp = LampAt(2);
        var counter = PlacedParts.Counter(new(3), 0, (float)(GateHeight), -3, 0, 0, 0, 1, 3);
        var delay = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(4), 0, (float)(GateHeight), 3, 0, 0, 0, 1);
        var latch = PlacedParts.Latch(new(5), 3, (float)(GateHeight), -3, 0, 0, 0, 1);
        var hit = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(6), 3, (float)(GateHeight), 3, 0, 0, 0, 1);
        var instances = new WorkshopInstances(plate, lamp, counter, delay, latch, hit);
        new WorkshopConnections(Signal(plate.Id, lamp.Id)).Validate(RuntimeTestServices.Core.Supply, instances);
        foreach (var (target, input) in new[] { (counter.Id, new PortId("ActivationIn")), (delay.Id, new PortId("ActivationIn")),
                     (latch.Id, new PortId("SetIn")), (latch.Id, new PortId("ResetIn")) })
            Assert.Equal(LevelRefusal, EditRefusal.Is(WorkshopEditRejection.LevelDrivesLevelInputOnly,
                () => new WorkshopConnections(Signal(plate.Id, target, input)).Validate(RuntimeTestServices.Core.Supply, instances)).Message);
        // A lamp that follows the plate's level takes no other signal; a pulse source alone still drives a (sticky) lamp.
        Assert.Equal("A level input takes exactly one source.", EditRefusal.Is(WorkshopEditRejection.LevelInputFollowsOneLevel,
            () => new WorkshopConnections(Signal(plate.Id, lamp.Id), Signal(hit.Id, lamp.Id)).Validate(RuntimeTestServices.Core.Supply, instances)).Message);
        new WorkshopConnections(Signal(hit.Id, lamp.Id)).Validate(RuntimeTestServices.Core.Supply, instances);
    }

    // Every activation port declares its signal kind (an output what it emits, an input what it admits); no electrical port has one.
    // Exactly the latch and the plate emit a level, and only the Signal lamp admits one.
    [Fact]
    public void EveryActivationPortDeclaresItsSignalKind()
    {
        var levelOutputs = new List<PartId>(); var levelInputs = new List<PartId>();
        foreach (var id in new[] { new PartId("switch"), new PartId("lamp"), new PartId("delay"), new PartId("domino"), new PartId("battery"), new PartId("bumper"),
                     new PartId("ball_detector"), new PartId("powered_gate"), new PartId("pressure_plate"), new PartId("counter"), new PartId("clock"), new PartId("latch") })
            foreach (var port in DeclaredPorts.Current.Of(id))
            {
                Assert.Equal(port.Domain == WorkshopConnectionDomain.Activation, port.Signal is { } kind && Enum.IsDefined(kind));
                if (port.Signal != WorkshopSignalKind.Level) continue;
                (port.Direction == WorkshopPortDirection.Output ? levelOutputs : levelInputs).Add(id);
            }
        Assert.Equal([new PartId("pressure_plate"), new PartId("latch")], levelOutputs);
        Assert.Equal([new PartId("lamp")], levelInputs);
    }

    [Fact]
    public void ThePlateCompilesItsLampAsALevelActivationWithATwelveTickReleaseHold()
    {
        var plate = Plate(1, -4, 0, .5f); var lamp = LampAt(2); var sticky = LampAt(3, 3);
        var hit = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(4), 3, (float)(GateHeight), 3, 0, 0, 0, 1);
        var nodes = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Bench([plate, lamp, sticky, hit], Signal(plate.Id, lamp.Id), Signal(hit.Id, sticky.Id)))
            .Nodes.ToArray();
        Assert.Equal(ActivationNodeKind.Level, nodes.Single(node => node.Owner == lamp.Id).Kind);
        Assert.Equal(ActivationNodeKind.StickyFirstInput, nodes.Single(node => node.Owner == sticky.Id).Kind);
        var source = nodes.Single(node => node.Owner == plate.Id);
        Assert.Equal((ActivationNodeKind.ContactLoadSource, 12u), (source.Kind, source.ReleaseHoldTicks));
        Assert.All(nodes.Where(node => node.Owner != plate.Id), node => Assert.Equal(0u, node.ReleaseHoldTicks));
        // The compiled hold is 0.1 s at each admitted cadence: 6, 12 and 24 ticks.
        uint HoldAt(SimulationCadence cadence) => Assert.Single(WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Bench([plate]) with
            { Settings = WorkshopCadenceSettings.Default() with { Simulation = cadence } }).Nodes.ToArray()).ReleaseHoldTicks;
        Assert.Equal((6u, 12u, 24u), (HoldAt(SimulationCadence.Hz60), HoldAt(SimulationCadence.Hz120), HoldAt(SimulationCadence.Hz240)));
    }

    [Fact]
    public void TheNetworkAdmitsAContactLoadLevelOnlyIntoOneLevelActivation()
    {
        var level = new ActivationNodeDeclaration(new(1), new(1), ActivationNodeKind.ContactLoadSource, default, ContactLoad: new(9), ReleaseHoldTicks: 12);
        var lamp = new ActivationNodeDeclaration(new(2), new(2), ActivationNodeKind.Level, default);
        var timer = new ActivationNodeDeclaration(new(3), new(3), ActivationNodeKind.Timer, default, 5);
        var hit = new ActivationNodeDeclaration(new(4), new(4), ActivationNodeKind.ContactSource, new(8));
        _ = new ActivationNetwork([level, lamp], [new(level.Id, lamp.Id, PortRole.ActivationIn)]);
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([level, timer], [new(level.Id, timer.Id, PortRole.ActivationIn)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([level, lamp, hit],
            [new(level.Id, lamp.Id, PortRole.ActivationIn), new(hit.Id, lamp.Id, PortRole.ActivationIn)]));
        // The hold is declared exactly on a contact-load level.
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([level with { ReleaseHoldTicks = 0 }], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([timer with { ReleaseHoldTicks = 12 }], []));
    }

    /// <summary>Drives the real compiled network (battery → plate → gate, plate ActivationOut → lamp) one committed tick per entry
    /// with that tick's contact-load phase, and records the plate level, the lamp, and the route the next Advance composes.</summary>
    private static List<(bool Plate, bool Lamp, bool NextRoute)> HoldTrace(params bool[] loaded)
    {
        var gate = Gate(1, 0); var battery = Battery(2, 0); var plate = Plate(3, -4, 0, .5f); var lamp = LampAt(4);
        var construction = Bench([gate, battery, plate, lamp], [.. Circuit(battery, plate, gate), Signal(plate.Id, lamp.Id)]);
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var row = Assert.Single(scene.ContactLoadSensors.ToArray());
        var prismatic=Array.FindIndex(scene.Prismatics.ToArray(),joint=>joint.BodyA==gate.Id);
        var contact = network.Contacts.Single(c => c.Owner == plate.Id).Contact;
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var trace = new List<(bool, bool, bool)>();
        for (var i = 0; i < loaded.Length; i++)
        {
            state = ActivationTestTicks.Advance(network, scene, state, [], new((ulong)i + 1), [],
                contactLoads: [new(row.Id, row.Frame, row.Region, loaded[i] ? 1f : 0f, loaded[i] ? ContactLoadPhase.Loaded : ContactLoadPhase.Empty)]);
            var committed = state;
            var next = TickControlComposition.Compose(scene.SupplyGraph, new([ElectricalEnable.Enabled]),
                c => network.ContactClosed(committed.Activations, network.ClearTimers(), c), PlacedParts.InitialElectrical(scene),
                PlacedParts.InitialStores(scene)).Supplied(prismatic);
            trace.Add((network.ContactClosed(state.Activations, network.ClearTimers(), contact), Latched(state.Activations, lamp.Id), next));
        }
        return trace;
    }
    private static bool[] Phases(params (bool Loaded, int Count)[] runs) => [.. runs.SelectMany(run => Enumerable.Repeat(run.Loaded, run.Count))];

    // Matrix row Rest (no dwell before activation): the plate, its lamp and the next route are high on the first Loaded tick.
    [Fact]
    public void TheLevelIsHighOnTheFirstQualifyingTick()
    {
        var trace = HoldTrace(Phases((false, 2), (true, 1)));
        Assert.Equal([(false, false, false), (false, false, false), (true, true, true)], trace);
    }

    // Matrix row Hold boundary: with n ticks since the last qualifying tick, lit while n ≤ 11, dark from n = 12.
    [Theory]
    [InlineData(1, true)]
    [InlineData(11, true)]
    [InlineData(12, false)]
    [InlineData(13, false)]
    public void TheLevelIsHeldThroughElevenTicksAndDarkFromTwelve(int n, bool lit) =>
        Assert.Equal((lit, lit, lit), HoldTrace(Phases((true, 1), (false, n)))[^1]);

    // Matrix rows Leave and Both domains: on every tick the plate level, its lamp and the gate route composed for the next Advance
    // are one committed value.
    [Fact]
    public void TheLampAndTheSuppliedContactShareOneHeldLevelOnEveryTick()
    {
        var trace = HoldTrace(Phases((true, 3), (false, 14)));
        Assert.Equal([.. Enumerable.Repeat(true, 3 + 11), .. Enumerable.Repeat(false, 3)], trace.Select(tick => tick.Plate).ToArray());
        Assert.All(trace, tick => Assert.True(tick.Plate == tick.Lamp && tick.Plate == tick.NextRoute, $"{tick}"));
    }

    // Matrix row Bounce: re-contact within 11 non-qualifying ticks keeps the level steadily high; a gap of 12 shows one dark tick.
    [Theory]
    [InlineData(11, 0)]
    [InlineData(12, 1)]
    public void ABounceGapOfElevenStaysLitAndTwelveShowsOneDarkTick(int gap, int dark)
    {
        var trace = HoldTrace(Phases((true, 2), (false, gap), (true, 2), (false, gap), (true, 1)));
        Assert.Equal(2 * dark, trace.Count(tick => !tick.Plate));
        Assert.All(trace, tick => Assert.True(tick.Plate == tick.Lamp && tick.Plate == tick.NextRoute, $"{tick}"));
    }

    // The hold is committed checkpoint state: a second compiled network continuing from the committed checkpoint (as after a
    // superseded candidate, or a fresh worker) releases on the same tick; Clear() admits it released.
    [Fact]
    public void TheReleaseHoldIsCommittedCheckpointState()
    {
        var plate = Plate(3, -4, 0, .5f); var lamp = LampAt(4);
        var construction = Bench([plate, lamp], Signal(plate.Id, lamp.Id));
        var networks = new[] { WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction), WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction) };
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var row = Assert.Single(scene.ContactLoadSensors.ToArray());
        var state = new ActivationCheckpoint(networks[0].Clear(), networks[0].ClearTimers(), networks[0].ClearMemory());
        Assert.Equal(0ul, Hold(state.Memory, state.Activations, plate).DueTick);
        var lit = new List<bool>();
        for (ulong tick = 1; tick <= 14; tick++)
        {
            var loaded = tick == 1;
            var network = networks[tick % 2];
            var candidate = ActivationTestTicks.Advance(network, scene, state, [], new(tick), [],
                contactLoads: [new(row.Id, row.Frame, row.Region, loaded ? 1f : 0f, loaded ? ContactLoadPhase.Loaded : ContactLoadPhase.Empty)]);
            // A superseded candidate (a Loaded read never committed) leaves the committed hold unchanged.
            _ = ActivationTestTicks.Advance(network, scene, state, [], new(tick), [],
                contactLoads: [new(row.Id, row.Frame, row.Region, 1f, ContactLoadPhase.Loaded)]);
            state = candidate;
            lit.Add(Latched(state.Activations, lamp.Id));
            Assert.Equal(lit[^1] ? 1ul + HoldTicks : 0ul, Hold(state.Memory, state.Activations, plate).DueTick);
        }
        Assert.Equal([.. Enumerable.Repeat(true, 12), false, false], lit);
    }

    // Matrix rows Rest and Underweight through the real compile and Advance path: a resting Basketball lights the lamp on the plate's
    // first Loaded tick; a 0.4 kg Domino leaves both dark.
    [Fact]
    public async Task ABasketballRestingOnThePlateLightsItsLampOnItsFirstLoadedTick()
    {
        var plate = Plate(3, -4, 0, .5f); var lamp = LampAt(5);
        var reads = await RunBench(Bench([plate, BallOn(4, -4, 0), lamp], Signal(plate.Id, lamp.Id)), 120);
        var first = reads.FindIndex(read => ContactClosed(read, plate));
        Assert.True(first > 0, "the plate loads during the run");
        Assert.True(Qualifying(reads[first], plate), "the first high tick is a qualifying tick (no dwell)");
        Assert.All(reads.Take(first), read => Assert.False(Latched(read.Activations, lamp.Id), $"dark before load at tick {read.Tick.Value}"));
        Assert.All(reads.Skip(first), read => Assert.True(Latched(read.Activations, lamp.Id), $"lit while the ball rests at tick {read.Tick.Value}"));
    }

    // Matrix row Bounce through the real path: a Basketball dropped 2 m onto the plate rebounds (a gap of non-qualifying ticks
    // between contacts, 7 in evidence-9r-5/probe-bounce-native.txt) yet the lamp stays lit from the first contact on.
    [Fact]
    public async Task ABasketballBouncingOnThePlateKeepsItsLampSteadilyLit()
    {
        var plate = Plate(3, -4, 0, .5f); var lamp = LampAt(5);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(4), -4, (float)(Face + .34 + 2), 0, 0, 0, 0, 1);
        var reads = await RunBench(Bench([plate, ball, lamp], Signal(plate.Id, lamp.Id)), 240);
        var first = reads.FindIndex(read => Qualifying(read, plate));
        Assert.True(first > 0, "the ball lands on the plate");
        // The landing presses the plate on its own impact tick, the tick the ball is struck back up (restitution slice: the
        // bounce is resolved in the substep that stops it, from the speculative gap, and still presses the face).
        var struck = reads.FindIndex(read => Enumerable.Range(0, read.Bodies.Count).Select(i => read.Bodies[i].Body)
            .Single(body => body.Id == ball.Id).Velocity.Y > 0);
        Assert.Equal(struck, first);
        var landed = reads.Skip(first).ToList();
        Assert.Contains(landed, read => !Qualifying(read, plate)); // control: the ball left the face between contacts
        Assert.All(landed, read => Assert.True(Latched(read.Activations, lamp.Id), $"lit through the bounce at tick {read.Tick.Value}"));
    }

    [Fact]
    public async Task AnUnderweightDominoLeavesThePlateLampDark()
    {
        var plate = Plate(3, -4, 0, .5f); var lamp = LampAt(5);
        var reads = await RunBench(Bench([plate, StandingOn(4, -4, 0), lamp], Signal(plate.Id, lamp.Id)), 120);
        Assert.All(reads, read => Assert.False(ContactClosed(read, plate) || Latched(read.Activations, lamp.Id), $"dark at tick {read.Tick.Value}"));
    }
}
