using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.BundleElements;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Declared package fields and evaluated parameter bindings match compiled runtime behavior.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class PackageRuntimeParityTests(NativeSceneFixture godot)
{
    private static readonly GpuBodyId Owner = new(1);

    private static RigidBodyMassProperties DeclaredMass(IMechanicalElement element)
    {
        var values = element.Metadata.Parameters.ToDictionary(p => new ParameterId(p.Key), p => p.Default);
        var stores = element is IGasStoreElement gas ? gas.GasStores : [];
        return element.MassFrame.Evaluate(values, GasMassReferences.Resolve(new(0), stores, values));
    }

    private static IReadOnlyList<BundlePackage> Packages()
    {
        var discovered = PackageDiscovery.Discover(twodog.Engine.ResolveProjectDir());
        Assert.Empty(discovered.Errors);
        return discovered.Packages;
    }

    /// <summary>F15-11: the Impact switch's declared trigger threshold is the compiled contact trigger's threshold, the Domino's
    /// declared topple threshold (the cosine of the topple angle) is the compiled orientation sensor's angle, and the Counter's declared
    /// count is the runtime's placed target count. The other signal declarations (level thresholds, pulse durations, latch modes, the other event kinds and port normals)
    /// have no runtime reader yet (evidence-9a-14/f15-11-runtime-readers.txt): the story that makes the runtime read one adds its
    /// comparison here, and port normals are held to unit length by the bundle validator.</summary>
    [Fact]
    public void EverySignalDeclarationTheRuntimeReadsEqualsTheRuntime()
    {
        _ = godot;
        var packages = Packages().ToDictionary(package => package.Declaration.Metadata.Id, package => package.Declaration, StringComparer.Ordinal);
        var impact = ((Abstractions.Signal.ISignalElement)packages["switch"]).SignalNodes.OfType<Abstractions.Signal.SignalContactDescriptor>().Single();
        // A contact trigger compiles for the balls that can strike it.
        var struck = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(Placed(new PartId("switch")), WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(2), 0, 6, 0, 0, 0, 0, 1))), new(1, 2));
        var trigger = Assert.Single(struck.Triggers.ToArray());
        Assert.Equal(packages["switch"].Metadata.Parameters.Single(p => p.Key == impact.ThresholdParameter.Value).Default, trigger.Threshold.Value);
        var domino = (Abstractions.Signal.ISignalElement)packages["domino"];
        // The compiler declares this threshold on a wired tile's orientation sensor.
        var wiredTile = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(PlacedParts.Domino(new(1), 0, 3, 0, 0, 0, 0, 1), PlacedParts.Lamp(new(2), 3, 1, 0, 0, 0, 0, 1)),
            Connections: new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"),
                WorkshopConnectionDomain.Activation))), new(1, 2));
        var compiledDegrees = 2 * Math.Acos((double)Assert.Single(wiredTile.OrientationSensors.ToArray()).Threshold.CosineHalfAngle) * 180 / Math.PI;
        var declaredDegrees = domino.SignalNodes.OfType<Abstractions.Signal.SignalOrientationDescriptor>().Single().ThresholdDegrees;
        Assert.True(Math.Abs(compiledDegrees - declaredDegrees) < .1,
            $"domino: topple threshold {declaredDegrees}° declared, {compiledDegrees}° compiled.");
        // 9A.32: the declared f32 orientation threshold is the compiled sensor's: the f32 cosine of half the declared 45° (cos 22.5°,
        // rounded once), with no narrower lane.
        var orientation = ((Abstractions.Signal.ISignalElement)packages["domino"]).SignalNodes.OfType<Abstractions.Signal.SignalOrientationDescriptor>().Single();
        Assert.Equal(45f, orientation.ThresholdDegrees);
        var compiledThreshold = Assert.Single(wiredTile.OrientationSensors.ToArray()).Threshold;
        Assert.Equal(OrientationThreshold.Degrees((float)(orientation.ThresholdDegrees)), compiledThreshold);
        Assert.Equal(((float)Math.Cos(Math.PI / 8)), (compiledThreshold.CosineHalfAngle));
        // C-Memory: the counter's target is its declared parameter, and the latch's memory reads the two inputs the shared law reads.
        Assert.Equal("target_count", ((Abstractions.Signal.ISignalElement)packages["counter"]).SignalNodes.OfType<Abstractions.Signal.SignalPulseCountDescriptor>().Single().TargetParameter.Value);
        Assert.Equal(new Abstractions.Signal.SignalMemoryDescriptor(new("signal")),
            ((Abstractions.Signal.ISignalElement)packages["latch"]).SignalNodes.OfType<Abstractions.Signal.SignalMemoryDescriptor>().Single());
        // Story 9A.22: every package's declared event kinds equal its compiled rows' kinds (EventRingProducerTests).
        // C-Lamp+Detector: the lamp's declared indicator input selects its node, and the detector's declared f32 aperture is the
        // compiled passage sensor's radius and rearm clearance, as numeric f32 values.
        Assert.Equal(new Abstractions.PortId("ActivationIn"), Assert.Single(((Abstractions.Signal.ISignalElement)packages["lamp"]).SignalPorts).Port);
        var aperture = ((Abstractions.Signal.ISignalElement)packages["ball_detector"]).SignalNodes.OfType<Abstractions.Signal.SignalPassageDescriptor>().Single();
        Assert.Equal((.65f, .02f), (aperture.ApertureRadius, aperture.RearmClearance));
        var sensor = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(), new WorkshopInstances(Placed(new PartId("ball_detector")))), new(1, 2)).PassageSensors.ToArray());
        Assert.Equal((.65f, .02f, 0f), (sensor.Radius.Value, sensor.RearmClearance.Value, sensor.MinimumCrossingSpeed.Value));
    }

    [Fact]
    public void EveryPackageDeclaresTheCompiledFootprintCollidersAndMaterial()
    {
        foreach (var package in Packages())
        {
            var declaration = package.Declaration;
            var id = new PartId(declaration.Metadata.Id);
            var placed = new WorkshopInstances(Placed(id));
            var scene = PlayRun.Compiled(placed).Scene;
            // The bench belongs to no part.
            var bodies = scene.Bodies.ToArray().Where(body => body.Id != placed.Identities.Bench).ToArray();
            Assert.True(new ElementFootprint(bodies.Length, bodies.Count(body => body.Motion != RigidMotionKind.Static), scene.Prismatics.Length, scene.Revolutes.Length) ==
                declaration.Footprint, $"{package.Package}: footprint {declaration.Footprint} declared.");
            var colliders = scene.Colliders.ToArray().Where(collider => collider.Body == Owner).ToArray();
            AssertColliders(package.Package, ExpectedColliders(TestBundle.Entry(id), TestBundle.Entry(id).Colliders, body: 0), colliders.Select(collider => (collider.Shape, collider.Pose, collider.Radius.Value,
                collider.HalfExtents)).ToArray());
            AssertMaterials(package.Package, TestBundle.Entry(id).Colliders, colliders, scene.Materials.ToArray());

        }
    }

    [Fact]
    public void EveryPackageDeclaresTheRuntimeParameterDefaultsAndBounds()
    {
        foreach (var package in Packages())
        {
            var id = package.Declaration.Metadata.Id;
            var expected = Parameters(id);
            var declared = package.Declaration.Metadata.Parameters;
            Assert.Equal(expected.Select(parameter => parameter.Key), declared.Select(parameter => parameter.Key));
            for (var i = 0; i < expected.Length; i++)
            {
                var (key, unit, kind, lane, runtimeDefault, admits, options) = expected[i];
                var parameter = declared[i];
                var where = $"{package.Package}.Metadata.Parameters[{i}] ({key})";
                Assert.Equal(unit, parameter.Unit);
                Assert.Equal(kind, parameter.Kind);
                Assert.Equal(options, parameter.Options);
                Assert.True(Narrow(lane, parameter.Default) == Narrow(lane, runtimeDefault), $"{where}: default {parameter.Default} declared, {runtimeDefault} at runtime.");
                Assert.True(admits(parameter.Minimum) && admits(parameter.Maximum), $"{where}: the runtime refuses a declared bound.");
                Assert.False(admits(Below(lane, parameter.Minimum)), $"{where}: the runtime admits below the declared minimum.");
                Assert.False(admits(Above(lane, parameter.Maximum)), $"{where}: the runtime admits above the declared maximum.");
            }
        }
    }

    /// <summary>PKG-1: each mechanical package's body is the compiled owner body: its motion, mass, linear drag and gravity.</summary>
    [Fact]
    public void EveryMechanicalPackageDeclaresTheCompiledBodyMotionMassDragAndGravity()
    {
        foreach (var package in Packages())
        {
            if (package.Declaration is not IMechanicalElement mechanical) continue;
            var scene = Compile(Placed(new PartId(mechanical.Metadata.Id)));
            var mass = DeclaredMass(mechanical);
            AssertBody(package.Package, mechanical.KinematicMode, mass.Mass, mass.LinearDrag, mass.Gravity,
                scene.Bodies.ToArray().Single(body => body.Id == Owner));
        }
    }

    /// <summary>Each admitted payload compiles its declared default material through the shared dynamic-body compiler.
    /// Adjustable payloads retain their complete parameter schema; configured Tennis values have separate behavioral coverage.</summary>
    [Fact]
    public void EveryPayloadPackageCompilesItsDeclaredMaterial()
    {
        var balls = Packages().Where(package => DeclaredPhysics.Of(new PartId(package.Declaration.Metadata.Id)).Mechanical?.TargetClasses
            .Contains(new TargetClassId("capture-payload")) == true).ToArray();
        Assert.NotEmpty(balls);
        foreach (var package in balls)
        {
            var ball = (IMechanicalElement)package.Declaration;
            var id = new PartId(ball.Metadata.Id);
            var collider = Assert.Single(TestBundle.Entry(id).Colliders, collider => collider.ShapeKind == ColliderShapeKind.Sphere);
            Assert.Equal(ColliderShapeKind.Sphere, collider.ShapeKind);
            Assert.Null(TestBundle.Entry(id).Fluid);
            Assert.Equal(Parameters(id.Value).Select(p => p.Key), ball.Metadata.Parameters.Select(p => p.Key));
            var scene = Compile(Placed(id));
            var body = Assert.Single(scene.Bodies.ToArray(), row => row.Id == Owner);
            var sphere = Assert.Single(scene.Colliders.ToArray(), row => row.Body == Owner && row.Shape == ColliderShapeKind.Sphere);
            var material = Assert.Single(scene.Materials.ToArray(), row => row.Id == sphere.Material);
            Assert.True(Same(collider.HalfExtents.X, sphere.Radius.Value) && Same(DeclaredMass(ball).Mass, body.Mass.Value) &&
                Same(collider.Material.Restitution, material.Restitution.Value) && Same(DeclaredMass(ball).LinearDrag, body.LinearDrag.Value) &&
                Same(collider.Material.Friction, material.Friction.Value) && Same(collider.Material.BounceThreshold, material.BounceThreshold.Value) &&
                Same(collider.Material.RollingResistance, material.RollingResistance.Value), $"{package.Package}: the compiled material differs from the package.");
            Assert.Equal(RigidMotionKind.Dynamic, body.Motion);
        }
    }

    /// <summary>Story 9A.12: each slider package declares the compiled prismatic joint and its moving body (frames, limits, collision,
    /// mass, drag, gravity, colliders and material), and the joint's stiffness, damping and starting compression come from the parameters
    /// the slider names. The part is compiled with every parameter at its declared maximum, so each key must bind its own value.</summary>
    [Fact]
    public void EverySliderPackageDeclaresTheCompiledPrismaticJointAndMovingBody()
    {
        var sliders = Packages().Where(package => package.Declaration is ISliderElement).ToArray();
        Assert.NotEmpty(sliders);
        foreach (var package in sliders)
        {
            var element = (ISliderElement)package.Declaration;
            var id = new PartId(element.Metadata.Id);
            var maxima = element.Metadata.Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.Maximum, StringComparer.Ordinal);
            var placed = Placed(id, maxima);
            var scene = Compile(placed);
            var joints = scene.Prismatics.ToArray();
            var declaredSliders = TestBundle.Entry(id).Mechanical!.Sliders;
            Assert.True(joints.Length == declaredSliders.Count, $"{package.Package}: {element.Sliders.Count} sliders declared, {joints.Length} compiled.");
            for (var i = 0; i < joints.Length; i++)
            {
                var (slider, joint, where) = (declaredSliders[i], joints[i], $"{package.Package}.Sliders[{i}]");
                Assert.Equal(Owner, joint.BodyA);
                AssertFrame(where + ".BaseFrame", slider.BaseFrame, joint.FrameA);
                AssertFrame(where + ".MovingFrame", slider.MovingFrame, joint.FrameB);
                Assert.True(slider.LowerLimit.Evaluate(maxima) == joint.Lower && slider.UpperLimit.Evaluate(maxima) == joint.Upper,
                    $"{where}: limits [{slider.LowerLimit}, {slider.UpperLimit}] declared, [{joint.Lower}, {joint.Upper}] compiled.");
                Assert.True((slider.Stiffness.Evaluate(maxima)) == (joint.Stiffness), $"{where}.StiffnessParameter binds {joint.Stiffness}.");
                Assert.True((slider.Damping.Evaluate(maxima)) == (joint.Damping), $"{where}.DampingParameter binds {joint.Damping}.");
                Assert.Equal(slider.BodiesCollide ? ConnectedCollision.Enabled : ConnectedCollision.Disabled, joint.Collision);
                var moving = scene.Bodies.ToArray().Single(body => body.Id == joint.BodyB);
                AssertBody(where + ".MovingBody", KinematicMode.Dynamic, MassFixtures.Evaluate(slider.MovingBody.MassFrame, element.Metadata.Parameters).Mass, MassFixtures.Evaluate(slider.MovingBody.MassFrame, element.Metadata.Parameters).LinearDrag,
                    MassFixtures.Evaluate(slider.MovingBody.MassFrame, element.Metadata.Parameters).Gravity, moving);
                // The moving body starts at the base frame, CompressionParameter below it along local Y (an unrotated placement).
                var compression = slider.Compression.Evaluate(maxima);
                var start = slider.BaseFrame.Position - slider.MovingFrame.Position - new System.Numerics.Vector3(0f, compression, 0f);
                var x = WorkshopInput.Position((placed.Cell.X + (float)placed.Local.X) / 16f + start.X);
                var y = WorkshopInput.Position((placed.Cell.Y + (float)placed.Local.Y) / 16f + start.Y);
                var z = WorkshopInput.Position((placed.Cell.Z + (float)placed.Local.Z) / 16f + start.Z);
                Assert.True(moving.Cell == new CellOrigin(x.Cell, y.Cell, z.Cell) && moving.Local == new LocalPosition(x.Local, y.Local, z.Local),
                    $"{where}.CompressionParameter: the moving body starts at {moving.Cell} {moving.Local}.");
                var colliders = scene.Colliders.ToArray().Where(collider => collider.Body == joint.BodyB).ToArray();
                var baked = TestBundle.Entry(id).Mechanical!.MovingBodyColliders[i];
                AssertColliders(where + ".MovingBody", baked, colliders.Select(collider => (collider.Shape, collider.Pose,
                    collider.Radius.Value, collider.HalfExtents)).ToArray());
                AssertMaterials(where + ".MovingBody", baked, colliders, scene.Materials.ToArray());
            }
        }
    }

    [Fact]
    public void EveryHingePackageDeclaresTheCompiledRevoluteJointAndCarriesItsMovingBody()
    {
        _ = godot;
        var hinges = Packages().Where(package => package.Declaration is IHingeElement).ToArray();
        Assert.NotEmpty(hinges);
        foreach (var package in hinges)
        {
            var element = (IHingeElement)package.Declaration;
            var id = new PartId(element.Metadata.Id);
            var placed = Placed(id);
            var scene = Compile(placed);
            var joints = scene.Revolutes.ToArray();
            var declaredHinges = TestBundle.Entry(id).Mechanical!.Hinges;
            var defaults = element.Metadata.Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.Default, StringComparer.Ordinal);
            Assert.True(joints.Length == declaredHinges.Count, $"{package.Package}: {element.Hinges.Count} hinges declared, {joints.Length} compiled.");
            for (var i = 0; i < joints.Length; i++)
            {
                var (hinge, joint, where) = (declaredHinges[i], joints[i], $"{package.Package}.Hinges[{i}]");
                Assert.Equal(Owner, joint.BodyA);
                AssertFrame(where + ".BaseFrame", new(hinge.BaseFrame.Position, hinge.BaseFrame.Rotation), joint.FrameA);
                AssertFrame(where + ".MovingFrame", new(hinge.MovingFrame.Position, hinge.MovingFrame.Rotation), joint.FrameB);
                Assert.True(hinge.LowerLimit == joint.Lower && hinge.UpperLimit == joint.Upper,
                    $"{where}: limits [{hinge.LowerLimit}, {hinge.UpperLimit}] declared, [{joint.Lower}, {joint.Upper}] compiled.");
                var frictionTorque = hinge.FrictionTorque.Evaluate(defaults);
                Assert.True(frictionTorque == joint.FrictionTorque, $"{where}: friction torque {frictionTorque} declared, {joint.FrictionTorque} compiled.");
                Assert.True(hinge.Travel == joint.Travel, $"{where}: travel {hinge.Travel} declared, {joint.Travel} compiled.");
                var compiledDrive = scene.RevoluteDrives.ToArray().Where(drive => drive.Joint == joint.Id).ToArray();
                if (hinge.Drive is { } drive)
                    Assert.Equal([new RevoluteDriveDeclaration(joint.Id, drive.TargetSpeed.Evaluate(defaults), drive.MaxTorque.Evaluate(defaults),
                        drive.MaxSpeed.Evaluate(defaults))], compiledDrive);
                else Assert.Empty(compiledDrive);
                Assert.Equal(hinge.BodiesCollide ? ConnectedCollision.Enabled : ConnectedCollision.Disabled, joint.Collision);
                var moving = scene.Bodies.ToArray().Single(body => body.Id == joint.BodyB);
                AssertBody(where + ".MovingBody", KinematicMode.Dynamic, MassFixtures.Evaluate(hinge.MovingBody.MassFrame, element.Metadata.Parameters).Mass, MassFixtures.Evaluate(hinge.MovingBody.MassFrame, element.Metadata.Parameters).LinearDrag,
                    MassFixtures.Evaluate(hinge.MovingBody.MassFrame, element.Metadata.Parameters).Gravity, moving);
                var colliders = scene.Colliders.ToArray().Where(collider => collider.Body == joint.BodyB).ToArray();
                var mechanical = TestBundle.Entry(id).Mechanical!;
                var baked = mechanical.MovingBodyColliders[mechanical.Sliders.Count + i];
                AssertColliders(where + ".MovingBody", ExpectedColliders(TestBundle.Entry(id), baked, mechanical.Sliders.Count + i + 1), colliders.Select(collider => (collider.Shape, collider.Pose,
                    collider.Radius.Value, collider.HalfExtents)).ToArray());
                AssertMaterials(where + ".MovingBody", baked, colliders, scene.Materials.ToArray());
            }
        }
    }

    // Story 9A.44 (D5): the analytic oracle that replaces the half-precision-era geometry golden. The declared lanes are bit-exact to their
    // packages (EveryPackageDeclaresTheCompiledFootprintCollidersAndMaterial); every derived lane is its closed form of those f32
    // inputs: each admitted principal moment within the 6 · 2^-24 inertia bound of the exact moment, and the capture volume's upper
    // bound the declared Y plus the margin with one f32 rounding.
    [Fact]
    public void EveryDerivedCompiledLaneIsItsF32ClosedForm()
    {
        _ = godot;
        var checkedMoments = 0; var checkedCaptures = 0;
        // CompoundInertiaTests holds the bodies of many overlapping solids, which have no closed form, to the shapes they are drawn with.
        foreach (var package in Packages().Where(package => !CompoundInertiaTests.Parts.Contains(package.Declaration.Metadata.Id)).OrderBy(package => package.Package, StringComparer.Ordinal))
        {
            var instance = Placed(new PartId(package.Declaration.Metadata.Id));
            var scene = Compile(instance);
            var admitted = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            foreach (var body in scene.Bodies.ToArray().Where(body => body.Motion == RigidMotionKind.Dynamic))
            {
                var collider = scene.Colliders.ToArray().First(row => row.Body == body.Id);
                double m = body.Mass.Value, r = collider.Radius.Value;
                double a = collider.HalfExtents.X, b = collider.HalfExtents.Y, c = collider.HalfExtents.Z;
                var exact = collider.Shape switch
                {
                    ColliderShapeKind.Sphere => (X: .4 * m * r * r, Y: .4 * m * r * r, Z: .4 * m * r * r),
                    ColliderShapeKind.Cylinder => (X: m * (r * r / 4 + b * b / 3), Y: m * r * r / 2, Z: m * (r * r / 4 + b * b / 3)),
                    ColliderShapeKind.Box => (X: m * (b * b + c * c) / 3, Y: m * (a * a + c * c) / 3, Z: m * (a * a + b * b) / 3),
                    _ => throw new InvalidOperationException($"{package.Package}: no closed-form inertia for a dynamic {collider.Shape}.")
                };
                // Principal axes may reverse sign or rotate inside an equal-moment eigenspace.
                // Compare the physical tensor in body coordinates, not the chosen quaternion representation.
                var frame = body.MassProperties.PrincipalFrame;
                var pose = collider.Pose.Rotation;
                if (package.Declaration.Metadata.Id == "windmill")
                {
                    // The compound rotor has a disk mass model; its first hub solid does not define its inertia.
                    exact = (m * .7 * .7 / 2, m * (3 * .7 * .7 + .075 * .075) / 12,
                        m * (3 * .7 * .7 + .075 * .075) / 12);
                    pose = CanonicalRotation.Identity;
                }
                if (body.Id == Owner && package.Declaration is IMechanicalElement mechanical &&
                    mechanical.MassFrame.Source.Kind == BodyMassSourceKind.CenteredInventory)
                {
                    // Centered gas owns translational mass only. Its dry carrier uses the declared fixed principal coefficients.
                    var parameters = mechanical.Metadata.Parameters.ToDictionary(p => new ParameterId(p.Key), p => p.Default);
                    var gas = Assert.IsAssignableFrom<IGasStoreElement>(mechanical);
                    var referenceMass = gas.GasStores.Sum(store => (double)store.ReferencePressure *
                        store.ReferenceVolume.Evaluate(parameters) / store.Material.R / store.ReferenceTemperature);
                    var dryMass = m - referenceMass;
                    var coefficients = mechanical.MassFrame.Source.DryMomentPerMass;
                    exact = (dryMass * coefficients.X, dryMass * coefficients.Y, dryMass * coefficients.Z);
                    var declaredFrame = mechanical.MassFrame.PrincipalFrame;
                    pose = new(declaredFrame.X, declaredFrame.Y, declaredFrame.Z, declaredFrame.W);
                }
                var offset = scene.Layout.GetBodyOffset(body.Id) + PhysicsGpuAbi.BodyPrincipalInertiaOffset;
                double Moment(int axis) => System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
                    admitted.AsSpan(offset + axis * PhysicsGpuAbi.PrincipalInertiaBytes));
                static double[,] Axes(CanonicalRotation q)
                {
                    // Independent normalized rotation, in the same double arithmetic as the shape oracle.
                    double x = q.X, y = q.Y, z = q.Z, w = q.W;
                    var scale = 2d / (x * x + y * y + z * z + w * w);
                    return new[,]
                    {
                        { 1 - scale * (y * y + z * z), scale * (x * y + w * z), scale * (x * z - w * y) },
                        { scale * (x * y - w * z), 1 - scale * (x * x + z * z), scale * (y * z + w * x) },
                        { scale * (x * z + w * y), scale * (y * z - w * x), 1 - scale * (x * x + y * y) }
                    };
                }
                var actualAxes = Axes(frame); var shapeAxes = Axes(pose);
                // A moving body whose first solid does not define its inertia: the shares of its mass its boxes carry, in collider order, or
                // null for a uniform density. The Trap door (EL-238 §2) is a light plate, a fifth of its mass, between two heavy weights; the
                // two arms are counted with the weights.
                var compounds = new Dictionary<string, double[]?> { ["passive_impact_scoop"] = null, ["reload_shuttle"] = null, ["trap_door"] = [.2, .4, .4, 0, 0],
                    ["diverter_powered"] = null, ["diverter_alternating"] = null };
                if (compounds.TryGetValue(package.Declaration.Metadata.Id, out var stated))
                {
                    // Defined-interface invariant (card §2): the moving body's declared mass frame is the compound of its visible boxes, to
                    // the declaration's stated figures. The expected tensor is the boxes' sum, each its stated share of the mass or its share
                    // by volume, turned by its pose and moved to the declared centre of mass. The declaration rounds the centre to 5e-5 m
                    // and the moments to 5e-6 kg·m², so the centroid bound is 1e-4 m (twice its rounding). The tensor bound is 3e-5 kg·m²:
                    // the moments' rounding plus the centre's, carried by the parallel axis (0.2 kg × 2 × 0.83 m × 5e-5 m = 1.7e-5).
                    var boxes = scene.Colliders.ToArray().Where(row => row.Body == body.Id).ToArray();
                    Assert.All(boxes, box => Assert.Equal(ColliderShapeKind.Box, box.Shape));
                    var volumes = boxes.Select(box => (double)box.HalfExtents.X * box.HalfExtents.Y * box.HalfExtents.Z).ToArray();
                    var shares = stated ?? [.. volumes.Select(volume => volume / volumes.Sum())];
                    var declared = body.MassProperties.LocalCentreOfMass;
                    double[] centre = [declared.X, declared.Y, declared.Z];
                    var compound = new double[3, 3];
                    var centroid = new double[3];
                    for (var index = 0; index < boxes.Length; index++)
                    {
                        var box = boxes[index];
                        var share = m * shares[index];
                        double hx = box.HalfExtents.X, hy = box.HalfExtents.Y, hz = box.HalfExtents.Z;
                        double[] own = [share * (hy * hy + hz * hz) / 3, share * (hx * hx + hz * hz) / 3, share * (hx * hx + hy * hy) / 3];
                        double[] at = [box.Pose.Translation.X, box.Pose.Translation.Y, box.Pose.Translation.Z];
                        double[] arm = [at[0] - centre[0], at[1] - centre[1], at[2] - centre[2]];
                        var reach = arm[0] * arm[0] + arm[1] * arm[1] + arm[2] * arm[2];
                        var boxAxes = Axes(box.Pose.Rotation);
                        for (var row = 0; row < 3; row++)
                        {
                            centroid[row] += shares[index] * at[row];
                            for (var column = 0; column < 3; column++)
                            {
                                for (var axis = 0; axis < 3; axis++) compound[row, column] += own[axis] * boxAxes[axis, row] * boxAxes[axis, column];
                                compound[row, column] += share * ((row == column ? reach : 0) - arm[row] * arm[column]);
                            }
                        }
                    }
                    for (var row = 0; row < 3; row++)
                    {
                        Assert.True(Math.Abs(centroid[row] - centre[row]) <= 1e-4,
                            $"{package.Package}: body {body.Id.Value} centroid [{row}] is {centroid[row]}, declared centre of mass {centre[row]}.");
                        for (var column = 0; column < 3; column++)
                        {
                            double actualTensor = 0;
                            for (var axis = 0; axis < 3; axis++) actualTensor += Moment(axis) * actualAxes[axis, row] * actualAxes[axis, column];
                            Assert.True(Math.Abs(actualTensor - compound[row, column]) <= 3e-5,
                                $"{package.Package}: body {body.Id.Value} inertia tensor [{row},{column}] is {actualTensor}, compound of its boxes {compound[row, column]}.");
                        }
                    }
                    checkedMoments++;
                    continue;
                }
                double[] shapeMoments = [exact.X, exact.Y, exact.Z];
                var scale = shapeMoments.Max();
                for (var row = 0; row < 3; row++)
                    for (var column = 0; column < 3; column++)
                    {
                        double actualTensor = 0, shapeTensor = 0;
                        for (var axis = 0; axis < 3; axis++)
                        {
                            actualTensor += Moment(axis) * actualAxes[axis, row] * actualAxes[axis, column];
                            shapeTensor += shapeMoments[axis] * shapeAxes[axis, row] * shapeAxes[axis, column];
                        }
                        Assert.True(Math.Abs(actualTensor - shapeTensor) / scale <= 6.0 / (1 << 24),
                            $"{package.Package}: body {body.Id.Value} inertia tensor [{row},{column}] is {actualTensor}, closed form {shapeTensor}.");
                    }
                checkedMoments++;
            }
            foreach (var residence in DeclaredPhysics.Of(instance.PartId).Mechanical?.ResidenceSensors ?? [])
            {
                var margin = residence.UpperMargin.Evaluate(DeclaredPhysics.Parameters(instance));
                // A capture volume compiles per payload: place one ball beside the part.
                var withBall = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
                    new WorkshopInstances(instance, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 3, 3, 0, 0, 0, 0, 1))), new(1, 2));
                foreach (var sensor in withBall.Sensors.ToArray())
                {
                    Assert.Equal(((float)((double)residence.Maximum.Y + margin)), (sensor.Maximum.Y));
                    Assert.Equal(((residence.Minimum.X), (residence.Minimum.Y), (residence.Minimum.Z), (residence.Maximum.X), (residence.Maximum.Z)),
                        ((sensor.Minimum.X), (sensor.Minimum.Y), (sensor.Minimum.Z), (sensor.Maximum.X), (sensor.Maximum.Z)));
                    checkedCaptures++;
                }
            }
        }
        Assert.True(checkedMoments > 0 && checkedCaptures > 0, "The oracle covered no dynamic body or capture volume.");

        // A parameterised length (the rows the retired golden held at 1, 3.6 and 8 m), against the pipe's physical closed form: its shell
        // Tube spans the whole length and both mouth reaches (half-length L/2 + 0.09, centred at x = 0) and its two collar tori sit at the
        // length's ends (x = ±L/2); nothing else depends on L, so every other lane is the baked collider's.
        var baked = TestBundle.Entry(new PartId("pipe")).Colliders;
        Assert.Equal(3, baked.Count);
        foreach (var length in new[] { 1f, 3.6f, 8f })
        {
            var compiled = Compile(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),Owner, 0, 3, 0, 0, 0, 0, 1, new InstanceParameterCollection([new(new("length"), length)]))).Colliders.ToArray()
                .Where(row => row.Body == Owner).ToArray();
            Assert.Equal(3, compiled.Length);
            Assert.Equal(ColliderShapeKind.Tube, compiled[0].Shape);
            Assert.Equal(((.5f * length + .09f), (0f)), ((compiled[0].HalfExtents.Y), (compiled[0].Pose.Translation.X)));
            Assert.Equal(((baked[0].Radius), (baked[0].HalfExtents.X)), ((compiled[0].Radius.Value), (compiled[0].HalfExtents.X)));
            Assert.Equal(((-.5f * length), (.5f * length)), ((compiled[1].Pose.Translation.X), (compiled[2].Pose.Translation.X)));
            for (var i = 1; i < 3; i++)
                Assert.Equal((ColliderShapeKind.Torus, (baked[i].Radius), (baked[i].HalfExtents.Y), (baked[i].HalfExtents.Z)),
                    (compiled[i].Shape, (compiled[i].Radius.Value), (compiled[i].HalfExtents.Y), (compiled[i].HalfExtents.Z)));
        }

        // The four delivered sliders at their default parameters (the rows the retired golden held), against the numbers each package
        // authors; a later slider's slice authors its own joint literals in its own tests (S3 residual R3). For example:
        // the Powered gate's blade travels 0 → 1.55 m on a 14 N/m, 4 N·s/m spring; the Springboard's plate 0.25 m down from a base
        // frame 0.14 m up, on its default 400 N/m, 0.2 N·s/m spring. Neither joint's bodies collide.
        var authored = new Dictionary<string, (float Lower, float Upper, float Stiffness, float Damping, System.Numerics.Vector3 Base, System.Numerics.Quaternion Rotation)>
        {
            ["wound_spring"] = (-.8f, 0f, 160f, 0f, new(0f, .9f, 0f), System.Numerics.Quaternion.Identity),
            ["powered_gate"] = (0f, 1.55f, 14f, 4f, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity),
            ["spring"] = (-.25f, 0f, 400f, .2f, new(0f, .14f, 0f), System.Numerics.Quaternion.Identity),
            ["linear_pusher"] = (0f, 2.4f, 0f, 0f, new(.85f, 0f, 0f),
                System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, -MathF.PI / 2f)),
        };
        foreach (var (key, row) in authored)
        {
            var joint = Assert.Single(Compile(Placed(new PartId(key))).Prismatics.ToArray());
            Assert.Equal(((row.Lower), (row.Upper), (row.Stiffness), (row.Damping)),
                ((joint.Lower), (joint.Upper), (joint.Stiffness), (joint.Damping)));
            Assert.Equal((row.Base, row.Rotation, System.Numerics.Vector3.Zero, row.Rotation),
                (joint.FrameA.Position, joint.FrameA.Rotation, joint.FrameB.Position, joint.FrameB.Rotation));
            Assert.Equal(ConnectedCollision.Disabled, joint.Collision);
        }
    }

    private static IPhysicsSceneDeclaration Compile(IWorkshopInstance instance) =>
        WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(instance)), new(1, 2));

    private static void AssertBody(string where, KinematicMode mode, float mass, float drag, System.Numerics.Vector3 gravity, RigidBodyDeclaration body)
    {
        Assert.True(body.Motion == mode switch
        {
            KinematicMode.Static => RigidMotionKind.Static,
            KinematicMode.Dynamic => RigidMotionKind.Dynamic,
            _ => throw new ArgumentException($"{where}: the runtime has no {mode} body.")
        }, $"{where}: {mode} declared, {body.Motion} compiled.");
        Assert.True(Same(mass, body.Mass.Value), $"{where}: mass {mass} declared, {body.Mass.Value} compiled.");
        Assert.True(Same(drag, body.LinearDrag.Value), $"{where}: linear drag {drag} declared, {body.LinearDrag.Value} compiled.");
        Assert.True(Same(gravity.X, body.Gravity.X) && Same(gravity.Y, body.Gravity.Y) && Same(gravity.Z, body.Gravity.Z),
            $"{where}: gravity {gravity} declared, {body.Gravity} compiled.");
    }

    private static void AssertFrame(string where, SliderFrame declared, ConstraintFrame compiled) =>
        Assert.True((declared.Position.X) == (compiled.Position.X) && (declared.Position.Y) == (compiled.Position.Y) &&
            (declared.Position.Z) == (compiled.Position.Z) && (declared.Rotation.X) == (compiled.Rotation.X) &&
            (declared.Rotation.Y) == (compiled.Rotation.Y) && (declared.Rotation.Z) == (compiled.Rotation.Z) &&
            (declared.Rotation.W) == (compiled.Rotation.W), $"{where}: {declared} declared, {compiled} compiled.");

    private static void AssertMaterials(string where, IReadOnlyList<ColliderDescriptor> declared, ColliderDeclaration[] colliders,
        ContactMaterialDeclaration[] materials)
    {
        for (var i = 0; i < colliders.Length; i++)
        {
            var runtime = materials.Single(material => material.Id == colliders[i].Material);
            var material = declared[i].Material;
            Assert.True(Same(material.Restitution, runtime.Restitution.Value) && Same(material.BounceThreshold, runtime.BounceThreshold.Value) &&
                Same(material.Friction, runtime.Friction.Value) && Same(material.RollingResistance, runtime.RollingResistance.Value),
                $"{where}.Colliders[{i}].Material: {material} declared, {runtime} at runtime.");
        }
    }

    private enum Lane { Single, Whole }

    private static float Narrow(Lane lane, float value) => lane switch
    {
        Lane.Single => value,
        Lane.Whole => MathF.Round(value),
        _ => throw new ArgumentException("Undefined lane.")
    };
    private static float Below(Lane lane, float value) => lane switch
    {
        Lane.Single => float.BitDecrement(value),
        Lane.Whole => value - 1,
        _ => throw new ArgumentException("Undefined lane.")
    };
    private static float Above(Lane lane, float value) => lane switch
    {
        Lane.Single => float.BitIncrement(value),
        Lane.Whole => value + 1,
        _ => throw new ArgumentException("Undefined lane.")
    };

    private static Func<float, bool> Admits(Action<float> place) => value =>
    {
        try { place(value); return true; }
        catch (ArgumentException) { return false; }
    };

    /// <summary>The runtime parameters a newly placed part starts from (MachineWorld.CaptureInstance) and the bounds its record admits.</summary>
    private static (string Key, ParameterUnit Unit, ParameterKind Kind, Lane Lane, float Default, Func<float, bool> Admits, string[] Options)[] Parameters(string id)
    {
        Func<float, bool> Generic(PartId part, string key) => Admits(value =>
        {
            var values = InstanceParameterCollection.Defaults(part).ToDictionary();
            values[new(key)] = value;
            WorkshopInput.Generic(RuntimeTestServices.Bundle, part, Owner, 0, 3, 0, 0, 0, 0, 1, new(values)).Validate(RuntimeTestServices.Bundle);
        });
        Func<float, bool> Wall(string key) => Admits(value =>
        {
            var values = WallFixture.Default.ToDictionary(pair => pair.Key, pair => pair.Value);
            values[new(key)] = value;
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), Owner, 0, 3, 0, 0, 0, 0, 1, new(values));
        });
        var enables = Enum.GetValues<ElectricalEnable>();
        return id switch
        {
            "ramp" =>
            [
                ("length", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 3f, Generic(new PartId("ramp"), "length"), []),
                ("width", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 1.3f, Generic(new PartId("ramp"), "width"), [])
            ],
            "wall" =>
            [
                ("width", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 3f, Wall("width"), []),
                ("height", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 2f, Wall("height"), []),
                ("thickness", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .25f, Wall("thickness"), [])
            ],
            "bumper" =>
            [
                ("strength", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 8f, Generic(new PartId("bumper"), "strength"), [])
            ],
            "battery" =>
            [
                // The owner defaults of 10 Oct 2026 (3600 J, 120 W, full, Enabled); the enable options are the runtime enum's names,
                // in its order, so the declared index is the compiled state.
                ("capacity", ParameterUnit.Joule, ParameterKind.Real, Lane.Single, 3600f, Generic(new PartId("battery"), "capacity"), []),
                ("power_limit", ParameterUnit.Watt, ParameterKind.Real, Lane.Single, 120f, Generic(new PartId("battery"), "power_limit"), []),
                ("initial_charge", ParameterUnit.None, ParameterKind.Real, Lane.Single, 1f, Generic(new PartId("battery"), "initial_charge"), []),
                ("enabled", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, Array.IndexOf(enables, ElectricalEnable.Enabled),
                    Generic(new PartId("battery"), "enabled"), Enum.GetNames<ElectricalEnable>())
            ],
            "pressure_plate" =>
            [
                ("minimum_mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, .5f,
                    Admits(value => PlacedParts.Plate(Owner, 0, 3, 0, (float)(value))), [])
            ],
            "counter" =>
            [
                ("target_count", ParameterUnit.None, ParameterKind.WholeNumber, Lane.Whole, 3f,
                    Generic(new PartId("counter"), "target_count"), [])
            ],
            "clock" =>
            [
                ("interval_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, 1f,
                    Admits(value => PlacedParts.Clock(Owner, 0, 3, 0, 0, 0, 0, 1, value)), [])
            ],
            "basket" =>
            [
                ("capture_margin", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .02f, Generic(new PartId("basket"), "capture_margin"), []),
                ("capture_speed_limit", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 1.5f, Generic(new PartId("basket"), "capture_speed_limit"), []),
                ("capture_dwell", ParameterUnit.Second, ParameterKind.Real, Lane.Single, .35f, Generic(new PartId("basket"), "capture_dwell"), []),
                ("capture_participation", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, 1f, Generic(new PartId("basket"), "capture_participation"), Enum.GetNames<SensorParticipation>()),
                ("force_support_margin", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 0f, Generic(new PartId("basket"), "force_support_margin"), []),
                ("force_maximum_acceleration", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, Lane.Single, 0f, Generic(new PartId("basket"), "force_maximum_acceleration"), [])
            ],
            "pool_pocket" =>
            [
                ("capture_speed_limit", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 1.5f, Generic(new PartId("pool_pocket"), "capture_speed_limit"), []),
                ("capture_dwell", ParameterUnit.Second, ParameterKind.Real, Lane.Single, .2f, Generic(new PartId("pool_pocket"), "capture_dwell"), []),
                ("capture_participation", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, 1f, Generic(new PartId("pool_pocket"), "capture_participation"), Enum.GetNames<SensorParticipation>())
            ],
            "cradle" => [("outlet_width", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 0f, Generic(new PartId("cradle"), "outlet_width"), [])],
            "weight_tray" => [("minimum_mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, 2f, Generic(new PartId("weight_tray"), "minimum_mass"), [])],
            "size_grate" => [("opening", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .62f, Generic(new PartId("size_grate"), "opening"), [])],
            "spring" =>
            [
                ("stiffness", ParameterUnit.NewtonPerMetre, ParameterKind.Real, Lane.Single, 400f, Generic(new PartId("spring"), "stiffness"), []),
                ("damping", ParameterUnit.NewtonSecondPerMetre, ParameterKind.Real, Lane.Single, .2f, Generic(new PartId("spring"), "damping"), []),
                ("initial_compression", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 0f, Generic(new PartId("spring"), "initial_compression"), [])
            ],
            "impact_lever" =>
            [
                ("beam_mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, 2f, Generic(new PartId("impact_lever"), "beam_mass"), []),
                ("initial_angle", ParameterUnit.Degree, ParameterKind.Real, Lane.Single, 0f, Generic(new PartId("impact_lever"), "initial_angle"), [])
            ],
            "pipe" =>
            [
                ("length", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 3.6f,
                    Generic(new PartId("pipe"), "length"), [])
            ],
            "delay" =>
            [
                ("delay_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, 1f,
                    Admits(value => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), Owner, 0, 3, 0, 0, 0, 0, 1, new InstanceParameterCollection([new(new ParameterId("delay_seconds"), (float)value)]))), [])
            ],
            "hold_timer" =>
            [
                ("hold_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, 2f,
                    Admits(value => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("hold_timer"), Owner, 0, 3, 0, 0, 0, 0, 1, new InstanceParameterCollection([new(new ParameterId("hold_seconds"), (float)value)]))), [])
            ],
            "weight" =>
            [
                ("mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, 4f,
                    Admits(value => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("weight"), Owner, 0, 3, 0, 0, 0, 0, 1, new([new(new ParameterId("mass"), (float)value)]))), [])
            ],
            "switch" =>
            [
                ("trigger_threshold", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, .8f,
                    Admits(value => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), Owner, 0, 3, 0, 0, 0, 0, 1, new([new(new ParameterId("trigger_threshold"), (float)value)]))), [])
            ],
            "motor" =>
            [
                ("speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, Lane.Single, 6f, Generic(new PartId("motor"), "speed"), []),
                ("torque", ParameterUnit.NewtonMetre, ParameterKind.Real, Lane.Single, 20f, Generic(new PartId("motor"), "torque"), [])
            ],
            "boxing_glove" =>
            [
                ("reach", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .8f, Generic(new("boxing_glove"), "reach"), []),
                ("punch_speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 4f, Generic(new("boxing_glove"), "punch_speed"), []),
                ("cooldown_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, .6f, Generic(new("boxing_glove"), "cooldown_seconds"), [])
            ],
            "flipper" =>
            [
                ("strike_speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, Lane.Single, 3f, Generic(new("flipper"), "strike_speed"), [])
            ],
            "mouse_motor" =>
            [
                ("run_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, 3f, Generic(new("mouse_motor"), "run_seconds"), []),
                ("speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, Lane.Single, 6f, Generic(new("mouse_motor"), "speed"), []),
                ("trigger_threshold", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, .8f, Generic(new("mouse_motor"), "trigger_threshold"), []),
                ("stamina", ParameterUnit.Joule, ParameterKind.Real, Lane.Single, 400f, Generic(new("mouse_motor"), "stamina"), []),
                ("power", ParameterUnit.Watt, ParameterKind.Real, Lane.Single, 48f, Generic(new("mouse_motor"), "power"), []),
                ("initial_charge", ParameterUnit.None, ParameterKind.Real, Lane.Single, 1f, Generic(new("mouse_motor"), "initial_charge"), []),
                ("enabled", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, Array.IndexOf(enables, ElectricalEnable.Enabled),
                    Generic(new("mouse_motor"), "enabled"), Enum.GetNames<ElectricalEnable>())
            ],
            "reload_shuttle" =>
            [
                ("speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 1f, Generic(new("reload_shuttle"), "speed"), []),
                ("force", ParameterUnit.Newton, ParameterKind.Real, Lane.Single, 180f, Generic(new("reload_shuttle"), "force"), []),
                ("minimum_mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, .1f, Generic(new("reload_shuttle"), "minimum_mass"), [])
            ],
            "trap_door" =>
            [
                ("counterweight", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, 6f, Generic(new("trap_door"), "counterweight"), [])
            ],
            "cage" =>
                [("door_opening", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 0f, Generic(new("cage"), "door_opening"), [])],
            "toy_revolver" =>
            [
                ("magazine", ParameterUnit.Joule, ParameterKind.Real, Lane.Single, 50f, Generic(new("toy_revolver"), "magazine"), []),
                ("charge_power", ParameterUnit.Watt, ParameterKind.Real, Lane.Single, 16f, Generic(new("toy_revolver"), "charge_power"), []),
                ("initial_charge", ParameterUnit.None, ParameterKind.Real, Lane.Single, 1f, Generic(new("toy_revolver"), "initial_charge"), []),
                ("enabled", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, Array.IndexOf(enables, ElectricalEnable.Enabled),
                    Generic(new("toy_revolver"), "enabled"), Enum.GetNames<ElectricalEnable>())
            ],
            "mixer" =>
            [
                ("speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, Lane.Single, 6f, Generic(new("mixer"), "speed"), []),
                ("torque", ParameterUnit.NewtonMetre, ParameterKind.Real, Lane.Single, 8f, Generic(new("mixer"), "torque"), [])
            ],
            "brake" =>
                [("torque_capacity", ParameterUnit.NewtonMetre, ParameterKind.Real, Lane.Single, 30f, Generic(new("brake"), "torque_capacity"), [])],
            "pipe_large" => [("length", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 3.6f, Generic(new("pipe_large"), "length"), [])],
            "airlift" =>
            [
                ("height", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 4f, Generic(new("airlift"), "height"), []),
                ("force", ParameterUnit.Newton, ParameterKind.Real, Lane.Single, 20f, Generic(new("airlift"), "force"), [])
            ],
            "ball_diverter" => [("position", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, -.5f, Generic(new("ball_diverter"), "position"), [])],
            "screw_slide" =>
                [("lead", ParameterUnit.MetrePerRadian, ParameterKind.Real, Lane.Single, .05f, Generic(new("screw_slide"), "lead"), [])],
            "pool_cue" => [("speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 3f, Generic(new("pool_cue"), "speed"), [])],
            "dynamo" =>
            [
                ("power_limit", ParameterUnit.Watt, ParameterKind.Real, Lane.Single, 120f, Generic(new("dynamo"), "power_limit"), []),
                ("max_torque", ParameterUnit.NewtonMetre, ParameterKind.Real, Lane.Single, 10f, Generic(new("dynamo"), "max_torque"), []),
                ("cut_in", ParameterUnit.RadianPerSecond, ParameterKind.Real, Lane.Single, 1f, Generic(new("dynamo"), "cut_in"), []),
                ("efficiency", ParameterUnit.None, ParameterKind.Real, Lane.Single, .8f, Generic(new("dynamo"), "efficiency"), []),
                ("enabled", ParameterUnit.None, ParameterKind.Choice, Lane.Whole, Array.IndexOf(enables, ElectricalEnable.Enabled),
                    Generic(new("dynamo"), "enabled"), Enum.GetNames<ElectricalEnable>())
            ],
            "trampoline" =>
            [
                ("tension", ParameterUnit.NewtonPerMetre, ParameterKind.Real, Lane.Single, 300f, Generic(new PartId("trampoline"), "tension"), []),
                ("damping_ratio", ParameterUnit.None, ParameterKind.Real, Lane.Single, 0.12f, Generic(new PartId("trampoline"), "damping_ratio"), [])
            ],
            "conveyor" =>
            [
                ("length", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 3f, Generic(new PartId("conveyor"), "length"), []),
                ("width", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 1.2f, Generic(new PartId("conveyor"), "width"), []),
                ("surface_per_radian", ParameterUnit.MetrePerRadian, ParameterKind.Real, Lane.Single, 2f / 3f, Generic(new PartId("conveyor"), "surface_per_radian"), [])
            ],
            "clutch" =>
            [
                ("close_seconds", ParameterUnit.Second, ParameterKind.Real, Lane.Single, .2f, Generic(new PartId("clutch"), "close_seconds"), [])
            ],
            "wound_spring" =>
            [
                ("stiffness", ParameterUnit.NewtonPerMetre, ParameterKind.Real, Lane.Single, 160f, Generic(new PartId("wound_spring"), "stiffness"), []),
                ("stroke", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .8f, Generic(new PartId("wound_spring"), "stroke"), []),
                ("winding_lead", ParameterUnit.MetrePerRadian, ParameterKind.Real, Lane.Single, .1f, Generic(new PartId("wound_spring"), "winding_lead"), [])
            ],
            "balloon" =>
            [
                ("mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, .5f, Generic(new("balloon"), "mass"), []),
                ("bounce", ParameterUnit.None, ParameterKind.Real, Lane.Single, .2f, Generic(new("balloon"), "bounce"), []),
                ("radius", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .36f, Generic(new("balloon"), "radius"), []),
                ("buoyancy", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, Lane.Single, 11.5f, Generic(new("balloon"), "buoyancy"), []),
                ("drag", ParameterUnit.InverseSecond, ParameterKind.Real, Lane.Single, .4f, Generic(new("balloon"), "drag"), [])
            ],
            "tennis" =>
            [
                ("mass", ParameterUnit.Kilogram, ParameterKind.Real, Lane.Single, .35f, Generic(new("tennis"), "mass"), []),
                ("bounce", ParameterUnit.None, ParameterKind.Real, Lane.Single, .85f, Generic(new("tennis"), "bounce"), []),
                ("radius", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .25f, Generic(new("tennis"), "radius"), []),
                ("buoyancy", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, Lane.Single, 0f, Generic(new("tennis"), "buoyancy"), []),
                ("drag", ParameterUnit.InverseSecond, ParameterKind.Real, Lane.Single, .04f, Generic(new("tennis"), "drag"), [])
            ],
            "windmill" =>
            [
                ("radians_per_force", ParameterUnit.RadianPerSecondPerNewton, ParameterKind.Real, Lane.Single, .6666667f, Generic(new("windmill"), "radians_per_force"), [])
            ],
            "fan" =>
            [
                ("supply", ParameterUnit.None, ParameterKind.Choice, Lane.Single, 0f, Generic(new("fan"), "supply"), ["Its own power", "Power", "Belt"]),
                ("powered", ParameterUnit.None, ParameterKind.Choice, Lane.Single, 1f, Generic(new("fan"), "powered"), ["Off", "On"]),
                ("force", ParameterUnit.Newton, ParameterKind.Real, Lane.Single, 9f, Generic(new("fan"), "force"), []),
                ("reach", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 5f, Generic(new("fan"), "reach"), []),
                ("width", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, .85f, Generic(new("fan"), "width"), [])
            ],
            "cannon" =>
            [
                // CAT-016 §9's store resize: capacity default 114 J, charge_power default 60 W.
                ("capacity", ParameterUnit.Joule, ParameterKind.Real, Lane.Single, 114f, Generic(new PartId("cannon"), "capacity"), []),
                ("charge_power", ParameterUnit.Watt, ParameterKind.Real, Lane.Single, 60f, Generic(new PartId("cannon"), "charge_power"), [])
            ],
            "linear_pusher" =>
            [
                ("stroke", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 2.4f, Generic(new PartId("linear_pusher"), "stroke"), []),
                ("speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 1.5f, Generic(new PartId("linear_pusher"), "speed"), []),
                ("acceleration", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, Lane.Single, 12f, Generic(new PartId("linear_pusher"), "acceleration"), []),
                ("force", ParameterUnit.Newton, ParameterKind.Real, Lane.Single, 40f, Generic(new PartId("linear_pusher"), "force"), [])
            ],
            "docking_lift" =>
            [
                ("travel", ParameterUnit.Metre, ParameterKind.Real, Lane.Single, 2f, Generic(new PartId("docking_lift"), "travel"), []),
                ("speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, Lane.Single, 1f, Generic(new PartId("docking_lift"), "speed"), []),
                ("force", ParameterUnit.Newton, ParameterKind.Real, Lane.Single, 120f, Generic(new PartId("docking_lift"), "force"), [])
            ],
            _ => []
        };
    }

    /// <summary>S3 (M3): placement reads only the package declaration. The Ramp's baked entry, re-identified as a package no test names
    /// and installed through the scoped declaration seams, is placed with exactly its declared defaults (length 3 m and width 1.3 m,
    /// RampElementDeclaration) and compiles one owner body carrying every baked collider; an identity with no declaration is refused
    /// by the production declaration lookup.</summary>
    [Fact]
    public void AnUnfamiliarDeclaredPackageIsPlacedFromItsDeclarationAlone()
    {
        _ = godot;
        var id = new PartId("unfamiliar_placed");
        var source = TestBundle.Entry(new PartId("ramp"));
        var entry = source with { Metadata = source.Metadata with { Id = id.Value } };
        Assert.NotEmpty(entry.Colliders);
        using (DeclaredPhysics.Scoped([entry]))
        using (DeclaredPorts.Scoped(TestBundle.Ports.Extend([(id, entry.Ports)])))
        {
            var placed = Assert.IsType<WorkshopGenericInstance>(Placed(id));
            Assert.Equal((id, Owner), (placed.PartId, placed.Id));
            // The shared pose: 3 m up at 16 cells per metre is cell 48 with no local offset, unrotated.
            Assert.Equal((new CellOrigin(0, 48, 0), new LocalPosition(0f, 0f, 0f), new CanonicalRotation(0f, 0f, 0f, 1f)),
                (placed.Cell, placed.Local, placed.Rotation));
            Assert.Equal(new Dictionary<ParameterId, float> { [new ParameterId("length")] = 3f, [new ParameterId("width")] = 1.3f },
                placed.Parameters.ToDictionary());
            var scene = Compile(placed);
            Assert.Single(scene.Bodies.ToArray(), body => body.Id == Owner);
            Assert.Equal(entry.Colliders.Count, scene.Colliders.ToArray().Count(collider => collider.Body == Owner));
        }
        Assert.Throws<InvalidOperationException>(() => Placed(new PartId("unregistered_payload")));
    }

    /// <summary>S3 (M4): a slider package is placed with the values it is given for its declared parameters. The Springboard's baked
    /// entry, re-identified and installed through the scoped seams, is placed with each parameter at its declared maximum
    /// (SpringboardElementDeclaration: stiffness 1200 N/m, damping 8 N·s/m, initial compression 0.2 m) and holds those values.
    /// Production validation refuses an omitted declared key and a value just above its declared maximum, and the declaration
    /// lookup refuses an identity with no declaration.</summary>
    [Fact]
    public void AnUnfamiliarSliderPackageIsPlacedWithEveryDeclaredParameterBound()
    {
        _ = godot;
        var id = new PartId("unfamiliar_slider");
        var source = TestBundle.Entry(new PartId("spring"));
        var entry = source with { Metadata = source.Metadata with { Id = id.Value } };
        Assert.NotEmpty(entry.Mechanical!.Sliders);
        var maxima = new Dictionary<string, float>(StringComparer.Ordinal) { ["stiffness"] = 1200f, ["damping"] = 8f, ["initial_compression"] = .2f };
        using (DeclaredPhysics.Scoped([entry]))
        using (DeclaredPorts.Scoped(TestBundle.Ports.Extend([(id, entry.Ports)])))
        {
            var placed = Placed(id, maxima);
            Assert.Equal(maxima.ToDictionary(pair => new ParameterId(pair.Key), pair => pair.Value), placed.Parameters.ToDictionary());
            var omitted = maxima.Where(pair => pair.Key != "damping").ToDictionary(StringComparer.Ordinal);
            Assert.Equal("Missing or unknown declared parameters.", Assert.Throws<ArgumentException>(() => Placed(id, omitted)).Message);
            var above = new Dictionary<string, float>(maxima, StringComparer.Ordinal) { ["stiffness"] = float.BitIncrement(1200f) };
            Assert.Equal("Invalid declared parameter value.", Assert.Throws<ArgumentException>(() => Placed(id, above)).Message);
        }
        Assert.Throws<InvalidOperationException>(() => Placed(new PartId("unregistered_payload"), maxima));
    }

    /// <summary>One newly placed instance of the part at the shared pose with its declared default parameters, as
    /// MachineWorld.CaptureInstance builds it. An identity with no declaration is refused by the production declaration lookup.</summary>
    internal static IWorkshopInstance Placed(PartId id) => WorkshopInput.Generic(RuntimeTestServices.Bundle, id, Owner, 0, 3, 0, 0, 0, 0, 1);

    /// <summary>One placed instance of the part at the shared pose with its declared parameters set to these values; production
    /// validation refuses a missing, unknown or out-of-range value.</summary>
    private static WorkshopGenericInstance Placed(PartId id, Dictionary<string, float> parameters) => WorkshopInput.Generic(RuntimeTestServices.Bundle,
        id, Owner, 0, 3, 0, 0, 0, 0, 1, new(parameters.Select(pair => new KeyValuePair<ParameterId, float>(new(pair.Key), pair.Value)).ToArray()));

    // Baked art is unscaled. Parameter bindings apply even at their default;
    // Weight's authored default scale is .136734*4+.453070 = 1.000006.
    // Evaluate the declared affine contract here, independently of BundleGeometry.
    private static ColliderDescriptor[] ExpectedColliders(CuriousContraptions.Bundle.BundleEntry entry, IReadOnlyList<ColliderDescriptor> baked, int body)
    {
        return baked.Select((shape, index) =>
        {
            float Value(GeometryComponent component, float unbound)
            {
                var bindings = entry.GeometryBindings.Where(b => b.Target == GeometryTarget.ForCollider(index, body) && b.Component == component).ToArray();
                if (bindings.Length == 0) return unbound;
                var binding = Assert.Single(bindings);
                var parameter = Assert.Single(entry.Metadata.Parameters, p => p.Key == binding.Parameter.Value);
                return binding.Multiplier * parameter.Default + binding.Offset;
            }
            return shape with
            {
                Radius = Value(GeometryComponent.Radius, shape.Radius),
                Offset = new(Value(GeometryComponent.OffsetX, shape.Offset.X), Value(GeometryComponent.OffsetY, shape.Offset.Y), Value(GeometryComponent.OffsetZ, shape.Offset.Z)),
                HalfExtents = new(Value(GeometryComponent.HalfExtentX, shape.HalfExtents.X), Value(GeometryComponent.HalfExtentY, shape.HalfExtents.Y), Value(GeometryComponent.HalfExtentZ, shape.HalfExtents.Z))
            };
        }).ToArray();
    }

    private static void AssertColliders(string package, IReadOnlyList<ColliderDescriptor> declared,
        (ColliderShapeKind Shape, RigidLocalPose Pose, float Radius, MetreVector HalfExtents)[] runtime)
    {
        Assert.True(declared.Count == runtime.Length, $"{package}: {declared.Count} colliders declared, {runtime.Length} at runtime.");
        for (var i = 0; i < runtime.Length; i++)
        {
            var (shape, pose, radius, halfExtents) = runtime[i];
            var collider = declared[i];
            var where = $"{package}.Colliders[{i}]";
            Assert.True(shape == collider.ShapeKind, $"{where}: shape {collider.ShapeKind} declared, {shape} at runtime.");
            Assert.True(Same(collider.Offset.X, pose.Translation.X) && Same(collider.Offset.Y, pose.Translation.Y) &&
                Same(collider.Offset.Z, pose.Translation.Z), $"{where}: offset {collider.Offset} declared, {pose.Translation} at runtime.");
            Assert.True((collider.Rotation.X) == (pose.Rotation.X) && (collider.Rotation.Y) == (pose.Rotation.Y) &&
                (collider.Rotation.Z) == (pose.Rotation.Z) && (collider.Rotation.W) == (pose.Rotation.W),
                $"{where}: rotation {collider.Rotation} declared, {pose.Rotation} at runtime.");
            var extents = collider.HalfExtents;
            // A sphere is its radius on every lane; a cylinder (r, h, r) is its radius and its half-height lane only (10.1); a hollow
            // kind carries its declared radius and three lanes unchanged (engine-hollow-shapes).
            var matches = shape switch
            {
                ColliderShapeKind.Tube or ColliderShapeKind.Torus or ColliderShapeKind.Frustum => Same(collider.Radius, radius) &&
                    Same(extents.X, halfExtents.X) && Same(extents.Y, halfExtents.Y) && Same(extents.Z, halfExtents.Z),
                ColliderShapeKind.Sphere => Same(extents.X, radius) && (extents.Y) == (extents.X) && (extents.Z) == (extents.X) &&
                    Same(0f, halfExtents.X) && Same(0f, halfExtents.Y) && Same(0f, halfExtents.Z),
                ColliderShapeKind.Cylinder => Same(extents.X, radius) && (extents.Z) == (extents.X) &&
                    Same(0f, halfExtents.X) && Same(extents.Y, halfExtents.Y) && Same(0f, halfExtents.Z),
                _ => Same(extents.X, halfExtents.X) && Same(extents.Y, halfExtents.Y) && Same(extents.Z, halfExtents.Z) && Same(0f, radius)
            };
            Assert.True(matches, $"{where}: half-extents {extents} declared, radius {radius} and {halfExtents} at runtime.");
        }
    }

    private static bool Same(float declared, float runtime) => declared == runtime;

    [Fact]
    public async System.Threading.Tasks.Task SceneSizedAllocationKeepsHundredsOfRowsAndMoreThanSixteenMovingBodiesDistinct()
    {
        _ = godot;
        var parts = Enumerable.Range(1, 40).Select(index => (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle,
            new PartId("powered_gate"), new((ulong)index), (float)((index - 1) % 8 * 3 - 12), 3, (float)((index - 1) / 8 * 3 - 6), 0, 0, 0, 1)).ToArray();
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(parts));
        var identities = construction.Instances.Identities;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        Assert.Equal(40, scene.Prismatics.Length);
        Assert.True(scene.Colliders.Length > 256);
        List<ulong> allocated = [identities.Bench.Value, identities.BenchMaterial.Value, .. identities.BenchColliders.Select(id => id.Value)];
        foreach (var part in parts)
        {
            var rows = identities[part.Id];
            allocated.Add(rows.Material.Value);
            allocated.AddRange(rows.Colliders.Select(id => id.Value));
            foreach (var slider in rows.Sliders)
            {
                allocated.AddRange([slider.Body.Value, slider.Material.Value, slider.Joint.Value]);
                allocated.AddRange(slider.Colliders.Select(id => id.Value));
                Assert.Equal(part.Id, Assert.Single(scene.Bodies.ToArray(), body => body.Id == slider.Body).Owner);
                Assert.Contains(scene.Prismatics.ToArray(), joint => joint.Id == slider.Joint && joint.BodyA == part.Id && joint.BodyB == slider.Body);
            }
        }
        Assert.Equal(allocated.Count, allocated.Distinct().Count());
        Assert.All(allocated, id => Assert.True(id > 40 && id < scene.NextIdentity));
        var reversed = new WorkshopInstances(parts.Reverse().ToArray()).Identities;
        Assert.All(parts, part => Assert.Equal(identities[part.Id].Sliders[0].Body, reversed[part.Id].Sliders[0].Body));
        var reads = await WorkshopIntegrationHarness.Observe(construction with { Revision = new(2) }, 12);
        foreach (var part in parts)
        {
            var moving = identities[part.Id].Sliders[0].Body;
            Assert.True(reads[0].Bodies.TryGet(moving, out var initial));
            Assert.True(reads[^1].Bodies.TryGet(moving, out var final));
            Assert.Equal(initial.Body.Id, final.Body.Id);
            Assert.Equal(initial.Body.Cell.X, final.Body.Cell.X);
            Assert.InRange(MathF.Abs(initial.Body.Local.X - final.Body.Local.X), 0, .0002f * 16);
            Assert.Equal(initial.Body.Cell.Z, final.Body.Cell.Z);
            Assert.InRange(MathF.Abs(initial.Body.Local.Z - final.Body.Local.Z), 0, .0002f * 16);
        }

    }

    [Fact]
    public void BundleValidationAllowsColliderCountsBeyondTheDeletedFixedSlots()
    {
        _ = godot;
        var plate = TestBundle.Entry(new PartId("pressure_plate"));
        var expanded = plate with { Colliders = [.. plate.Colliders, .. Enumerable.Repeat(plate.Colliders[0], 300)] };
        var errors = CuriousContraptions.Bundle.BundleValidator.Validate([new(expanded.Metadata.Id, expanded)]);
        Assert.Empty(errors);
    }
}
