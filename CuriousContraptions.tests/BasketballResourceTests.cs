using System.Reflection;
using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class BasketballResourceTests(NativeSceneFixture godot)
{
    [Fact]
    public void GenericBumperWorkPreservesF32AndRejectsMissingOrInvalidDeclarations()
    {
        var declared = (WorkshopGenericInstance)PlacedParts.Bumper(new(2), 0, 4, 0, strength: 8.000001f);
        Assert.Equal(8.000001f, declared.Parameters[new("strength")]);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 6, 0, 0, 0, 0, 1), declared));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var admitted = PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        Assert.Equal(8.000001f, System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
            admitted.AsSpan(scene.World.ContactWorkOffset(0) + 16)));
        var saved = new WorkshopSavedConstruction(construction, new(3));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
        // A missing or nonfinite declared strength is no Bumper.
        Assert.ThrowsAny<ArgumentException>(() => (declared with { Parameters = InstanceParameterCollection.Empty }).Validate(RuntimeTestServices.Bundle));
        Assert.ThrowsAny<ArgumentException>(() => PlacedParts.Bumper(new(2), 0, 4, 0, strength: float.NaN));
    }

    [Fact]
    public void TheBundleAndSceneUseDeclaredNumericMaterials()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        // Each package's declared f32 material compiles exactly (the generic dynamic-body compile): Basketball 0.34 m, 1 kg,
        // restitution 0.55, rolling 0.035; Bowling 0.28 m, 4 kg, restitution 0.14, rolling 0.03 (CAT-014, owner 9 Oct 2026).
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), -1, 2, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new(2), 1, 2, 0, 0, 0, 0, 1))), new(1, 2));
        (float Radius, float Mass, float Bounce, float Rolling) Values(ulong id)
        {
            var body = Assert.Single(scene.Bodies.ToArray(), row => row.Id == new GpuBodyId(id));
            var owned = scene.Colliders.ToArray().Where(row => row.Body == body.Id).ToArray();
            var sphere = Assert.Single(owned, row => row.Shape == ColliderShapeKind.Sphere);
            var surface = Assert.Single(scene.Materials.ToArray(), row => row.Id == sphere.Material);
            return (sphere.Radius.Value, body.Mass.Value, surface.Restitution.Value, surface.RollingResistance.Value);
        }
        Assert.Equal((.34f, 1f, .55f, .035f), Values(1));
        Assert.Equal((.28f, 4f, .14f, .03f), Values(2));
        var ball = registry.Create(new PartId("ball"));
        var bowling = registry.Create(new PartId("bowling"));
        try
        {
            godot.Tree.Root.AddChild(ball); godot.Tree.Root.AddChild(bowling);
            static float Radius(MachinePart part) => part.Visual.GetChildren().OfType<MeshInstance3D>()
                .Select(n => n.Mesh).OfType<SphereMesh>().Single().Radius;
            // The committed scene art is the declared collider: its f32 mesh radius is the package's f32 sphere radius (no runtime resize).
            Assert.Equal(Assert.Single(DeclaredPhysics.Of(new PartId("ball")).Colliders, child => child.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Sphere).HalfExtents.X, Radius(ball));
            Assert.Equal(Assert.Single(DeclaredPhysics.Of(new PartId("bowling")).Colliders).HalfExtents.X, Radius(bowling));
            Assert.Equal((.34f, .28f), (Radius(ball), Radius(bowling)));
            Assert.Equal(new Color(0.27f, 0.39f, 0.61f), bowling.Definition.Color);
        }
        finally { ball.GetParent()?.RemoveChild(ball); ball.Free(); bowling.GetParent()?.RemoveChild(bowling); bowling.Free(); }
    }

    /// <summary>The Basketball's seam is a marking, not a physical property of the ball (owner ruling, 16 December 2026; owner decision
    /// 24i rules the same for the Tennis ball's seam): it is printed flush on the sphere with no collider, and the ball's only solid is its
    /// 0.34 m sphere. Every stripe vertex lies between the sphere's radius and 0.5 mm beyond it, the print bound FaceMarkingTests uses:
    /// the replaced stripe, a torus standing 10 mm proud, reaches 0.35 m, and a stripe buried in the ball dips inside 0.34 m. The band is
    /// open, in the scene's darker orange, at its authored 24 mm width on the great circle tilted 35° about z (CAT-001; a missing band is
    /// 24 mm short of that width, and a stripe 1° off that circle lifts its rim about 6 mm from the circle's plane), and no facet between
    /// its vertex columns dips inside the sphere. The compiled ball has exactly one collider, its sphere of radius 0.34 m: the replaced
    /// seam was a second collider, a torus.</summary>
    [Fact]
    public void TheSeamIsPrintedFlushOnTheSphereAndTheBallHasOnlyItsSphereCollider()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var part = registry.Create(new PartId("ball"));
        try
        {
            godot.Tree.Root.AddChild(part);
            part.EnsureConstructed();
            var sphere = part.GetNode<MeshInstance3D>("Visual/Visual_Sphere");
            var stripe = part.GetNode<MeshInstance3D>("Visual/Visual_Stripe");
            var toRoot = part.GlobalTransform.AffineInverse();
            var spherePose = toRoot * sphere.GlobalTransform;
            var r = Assert.IsType<SphereMesh>(sphere.Mesh).Radius * spherePose.Basis.Scale.X;
            Assert.Equal(.34f, r);
            const float print = .0005f;
            var vertices = VisibleSolidColliderTests.VerticesInRoot(part, stripe);
            Assert.All(vertices, v => Assert.InRange(v.DistanceTo(spherePose.Origin), r, r + print));
            var band = Assert.IsType<CylinderMesh>(stripe.Mesh);
            Assert.False(band.CapTop || band.CapBottom, "the stripe band is capped");
            Assert.Equal(new Color(.576f, .294f, .132f),
                Assert.IsType<StandardMaterial3D>(stripe.GetActiveMaterial(0)).AlbedoColor);
            var bandPose = toRoot * stripe.GlobalTransform;
            Assert.True(MathF.Min(band.TopRadius, band.BottomRadius) * bandPose.Basis.Scale.X * MathF.Cos(MathF.PI / band.RadialSegments) >= r,
                "a stripe facet dips inside the sphere");
            var width = band.Height * bandPose.Basis.Scale.Y;
            Assert.InRange(width, .024f - print, .024f + print);
            var tilt = 35f * MathF.PI / 180;
            var normal = new Vector3(MathF.Sin(tilt), MathF.Cos(tilt), 0f);
            Assert.All(vertices, v => Assert.InRange((v - spherePose.Origin).Dot(normal), -width / 2 - print, width / 2 + print));
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1),
                WorkshopCadenceSettings.Default(), new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 2, 0, 0, 0, 0, 1))),
                new(1, 2));
            var collider = Assert.Single(scene.Colliders.ToArray(), c => c.Body == new GpuBodyId(1));
            Assert.Equal(ColliderShapeKind.Sphere, collider.Shape);
            Assert.Equal(.34f, collider.Radius.Value);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { part.GetParent()?.RemoveChild(part); part.Free(); }
    }

    [Fact]
    public void DelayArtworkUsesSharedFullTurnAndSourcePhasePalette()
    {
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var delay=(MachinePart)registry.Create(new PartId("delay"));
        try
        {
            godot.Tree.Root.AddChild(delay);
            var hand=delay.Visual.GetNode<Node3D>("CountdownHand");
            var indicator=delay.Visual.GetChildren().OfType<MeshInstance3D>()
                .Single(mesh=>mesh.Position==new Vector3(0,-.35f,.37f));
            foreach(var (phase,progress,colour) in new[] {
                (ActivationTimerPhase.Ready,0f,new Color("#556573")),
                (ActivationTimerPhase.Counting,.25f,new Color("#e8b764")),
                (ActivationTimerPhase.Finished,1f,new Color("#4aab94")) })
            {
                for (var i = 0; i < delay.Definition.Presentation.Bindings.Count; i++)
                {
                    var binding = delay.Definition.Presentation.Bindings[i];
                    if (binding.Driver == CuriousContraptions.Abstractions.PresentationDriver.CommittedTimerProgress)
                        delay.ApplyDeclaredProperty(i, WorkshopDeclaredPresentation.Value(binding.Property, float.Lerp(binding.From, binding.To, progress)));
                    else if (binding.Mapping == CuriousContraptions.Abstractions.PresentationValueMapping.StateValues)
                        delay.ApplyDeclaredProperty(i, WorkshopDeclaredPresentation.Value(binding.Property, binding.StateValues!.Value.Map(phase)));
                }
                var actual=((StandardMaterial3D)indicator.MaterialOverride).AlbedoColor;
                Assert.Equal((float)colour.R,actual.R); Assert.Equal((float)colour.G,actual.G); Assert.Equal((float)colour.B,actual.B);
                Assert.InRange(Math.Abs(hand.Rotation.Z-(float)((double)(float)(-Math.Tau)*(double)progress)),0,.00001);
            }
        }
        finally {delay.GetParent()?.RemoveChild(delay);delay.Free();}
    }

    /// <summary>Story 9A.25b: a one-shot cue's sample at <paramref name="amount"/> of its declared curve, applied to every binding of the
    /// part exactly as MachineWorld applies the Animation worker's declared samples.</summary>
    private static void ApplyCue(MachinePart part, float amount)
    {
        var bindings = part.Definition.Presentation.Bindings;
        for (var i = 0; i < bindings.Count; i++)
            part.ApplyDeclaredProperty(i, CuriousContraptions.Presentation.AnimationValue.Blend(
                WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].From),
                WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].To), new(amount)));
    }

    [Fact]
    public void ReceiverHaloFollowsTheDeclaredCaptureBlendAndRestsOnItsNeutralPalette()
    {
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var receiver=(MachinePart)registry.Create(new PartId("basket"));
        try
        {
            godot.Tree.Root.AddChild(receiver);
            var halo=receiver.Visual.GetChildren().OfType<MeshInstance3D>().Single(mesh=>mesh.Mesh is TorusMesh);
            var material=(StandardMaterial3D)halo.MaterialOverride;
            var neutral=new Color("#556573");
            Assert.All(receiver.Definition.Presentation.Bindings, binding =>
                Assert.Equal((CuriousContraptions.Abstractions.PresentationDriver.Event, CuriousContraptions.Abstractions.SimulationEventKind.Captured), (binding.Driver, binding.Event)));
            receiver.ResetPhysicalVisuals(); // construction/Reset restore the declared neutral palette
            Assert.Equal((float)neutral.R,material.AlbedoColor.R); Assert.Equal((float)neutral.G,material.AlbedoColor.G);
            var resting=material.AlbedoColor;
            ApplyCue(receiver, 1);
            Assert.Equal(1,material.AlbedoColor.R); Assert.Equal(1,material.AlbedoColor.G); Assert.Equal(1,material.AlbedoColor.B);
            // Defect: a capture nobody sees. The workshop's light draws a pale rest colour as white too: the old pale green had nine tenths of
            // the captured luminance and looked the same. A factor of two keeps them clearly apart.
            Assert.True(resting.Luminance<material.AlbedoColor.Luminance/2, $"The resting halo {resting} is too close to the captured {material.AlbedoColor}.");
            ApplyCue(receiver, .5f);
            Assert.InRange(material.AlbedoColor.R,(float)neutral.R+.01f,.99f);
            // A non-finite cue value is refused where it is made, so it never reaches the halo.
            Assert.ThrowsAny<ArgumentException>(() => ApplyCue(receiver, float.NaN));
            Assert.InRange(material.AlbedoColor.R,(float)neutral.R+.01f,.99f);
            receiver.ResetPhysicalVisuals();
            Assert.Equal((float)neutral.R,material.AlbedoColor.R); Assert.Equal((float)neutral.G,material.AlbedoColor.G);
        }
        finally { receiver.GetParent()?.RemoveChild(receiver); receiver.Free(); }
    }

    [Fact]
    public void BumperAndSwitchArtworkFollowOneDeclaredBlendAndHoldOnInvalidSamples()
    {
        var registry=new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var bumper=(MachinePart)registry.Create(new PartId("bumper"));
        var toggle=(MachinePart)registry.Create(new PartId("switch"));
        try
        {
            godot.Tree.Root.AddChild(bumper); godot.Tree.Root.AddChild(toggle);
            var head=bumper.Visual.GetNode<Node3D>("BumperHead");
            var ring=bumper.Visual.GetNode<MeshInstance3D>("ImpactRing");
            var button=toggle.Visual.GetChildren().OfType<MeshInstance3D>().Single(mesh=>mesh.Mesh is CylinderMesh);
            Assert.All(bumper.Definition.Presentation.Bindings, binding => Assert.Equal(CuriousContraptions.Abstractions.SimulationEventKind.Impact, binding.Event));
            Assert.All(toggle.Definition.Presentation.Bindings, binding => Assert.Equal(CuriousContraptions.Abstractions.SimulationEventKind.TriggerActivated, binding.Event));
            ApplyCue(bumper, 1); ApplyCue(toggle, 1);
            Assert.Equal(Vector3.One*.88f,head.Scale); Assert.Equal(Vector3.One*1.24f,ring.Scale);
            Assert.Equal((float)(203d/255),((StandardMaterial3D)ring.MaterialOverride).AlbedoColor.G);
            var pressed=new Color("#bff5b0");
            Assert.Equal(-.02f,button.Position.Y);
            Assert.Equal((float)pressed.G,((StandardMaterial3D)button.MaterialOverride).AlbedoColor.G);
            // An out-of-range or non-finite cue amount is refused where it is made, so the committed value holds.
            Assert.ThrowsAny<ArgumentException>(() => ApplyCue(bumper, float.NaN));
            Assert.ThrowsAny<ArgumentException>(() => ApplyCue(bumper, 1.5f));
            Assert.Equal(Vector3.One*.88f,head.Scale);
            bumper.ResetPhysicalVisuals(); toggle.ResetPhysicalVisuals();
            Assert.Equal(Vector3.One,head.Scale); Assert.Equal(Vector3.One,ring.Scale);
            Assert.Equal((float)(55d/255),((StandardMaterial3D)ring.MaterialOverride).AlbedoColor.G);
            Assert.Equal(.06f,button.Position.Y);
            Assert.Equal((float)toggle.Definition.Color.R,((StandardMaterial3D)button.MaterialOverride).AlbedoColor.R);
        }
        finally
        {
            bumper.GetParent()?.RemoveChild(bumper); bumper.Free();
            toggle.GetParent()?.RemoveChild(toggle); toggle.Free();
        }
    }

    [Fact]
    public void ADeclaredDelayPartBindsTheDelayCurve()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var part = registry.Create(new PartId("delay"));
        try
        {
            part.EnsureConstructed();
            Assert.DoesNotContain(part.Definition.Presentation.Bindings, b => b.Driver == CuriousContraptions.Abstractions.PresentationDriver.Event);
            Assert.Contains(part.Definition.Presentation.Bindings, b => b.Driver == CuriousContraptions.Abstractions.PresentationDriver.CommittedTimerProgress);
            Assert.Contains(part.Definition.Presentation.Bindings, b => b.Driver == CuriousContraptions.Abstractions.PresentationDriver.CommittedTimerPhase);
        }
        finally { part.Free(); }
    }

    [Fact]
    public void TheMachinePartIsSealedAndHasNoConstructionHook()
    {
        Assert.True(typeof(MachinePart).IsSealed);
        Assert.Null(typeof(MachinePart).GetMethod("Build", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
    }

    [Fact]
    public void UnknownCatalogueRejectsBeforeConstruction()
    {
        // C-Balls: a ball's material is its bundle entry alone (no separate material to omit), so only an unknown part is refused here.
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        Assert.Throws<ArgumentException>(() => registry.Create(new PartId("unsupported")));
        Assert.Throws<ArgumentException>(() => registry.Create(new PartId("999")));
    }

    [Fact]
    public void CurrentGameAssemblyDoesNotContainCpuPhysicalSolverOrReferenceAssembly()
    {
        var game = typeof(MachineWorld).Assembly;
        Assert.DoesNotContain(game.GetTypes(), t => t.Namespace is { } ns &&
            (ns.StartsWith("CuriousContraptions.Physics", StringComparison.Ordinal) ||
             ns.StartsWith("CuriousContraptions.Geometry", StringComparison.Ordinal)));
        Assert.DoesNotContain(game.GetReferencedAssemblies(), a => a.Name == "CuriousContraptions.Geometry");
        Assert.Null(typeof(MachineWorld).GetMethod("Start"));
        Assert.Null(typeof(MachineWorld).GetMethod("Step"));
        Assert.Null(typeof(MachineWorld).GetMethod("Restore"));
    }

    [Theory]
    [InlineData(WorkshopSimulationPhase.Running, true)]
    [InlineData(WorkshopSimulationPhase.Completed, true)]
    [InlineData(WorkshopSimulationPhase.Faulted, true)]
    [InlineData(WorkshopSimulationPhase.Running, false)]
    [InlineData(WorkshopSimulationPhase.Completed, false)]
    [InlineData(WorkshopSimulationPhase.Faulted, false)]
    public async Task ActualWorldKeepsLaterCommittedPhaseWhenOriginalRunAckArrives(WorkshopSimulationPhase phase, bool sceneBeforeAck)
    {
        await using var client = new HeldWorkshopClient();
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
            var run = world.RunWorkshop();
            Assert.Equal(WorkshopSimulationPhase.Starting, world.WorkshopPhase);
            var tick = phase == WorkshopSimulationPhase.Completed ? 3600UL :
                phase == WorkshopSimulationPhase.Faulted ? 0UL : 1UL;
            // The worker tells of a Run's end in a message of its own, not in a tick.
            client.NextRead = new(default, phase == WorkshopSimulationPhase.Completed ? WorkshopResponseKind.AutonomousEndpoint : WorkshopResponseKind.Read,
                new(phase == WorkshopSimulationPhase.Faulted ? WorkshopCommandOutcome.Faulted : WorkshopCommandOutcome.Applied,
                    phase == WorkshopSimulationPhase.Faulted ? WorkshopRejection.Capacity : WorkshopRejection.None),
                phase, new(new(1), new(tick), new(tick), default, new(tick + 1)));
            client.AdmitPendingRead(); // Actual callback admission may precede the next scene frame.
            if (sceneBeforeAck) world._Process(0);
            Assert.Equal(sceneBeforeAck ? phase : WorkshopSimulationPhase.Starting, world.WorkshopPhase);
            var original = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
                new(new(1), default, new(0), default, new(1)), new(11, 23), Cadence: new(1), Projection: new(1));
            client.RunAck.SetResult(original);
            var completion = await run;
            Assert.Equal(original, client.LastDelivery.Response);
            Assert.Equal(WorkshopCommandOutcome.Applied, completion.Result.Outcome);
            Assert.False(completion.Applicable);
            if (!sceneBeforeAck) world._Process(0);
            Assert.Equal(phase == WorkshopSimulationPhase.Running, world.Running);
            Assert.Equal(phase, world.WorkshopPhase);
            Assert.Equal(tick, world.WorkshopRead.Tick.Value);
            var reset = await world.ResetWorkshop();
            Assert.True(reset.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, reset.Result.Outcome);
            Assert.Equal(WorkshopSimulationPhase.Building, world.WorkshopPhase);
            Assert.False(world.Running);
            Assert.Equal(0UL, world.WorkshopRead.Tick.Value);
            Assert.Equal(2UL, world.WorkshopRead.Epoch.Value);
        }
        finally { world.Free(); }
    }

    [Fact]
    public async Task ActualWorldRestoresBuildingOnGenuineRejectedRunBeforeRendering()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient(initialOperation: new(ulong.MaxValue - 1));
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(transport.Client));
            transport.HoldNextDispatch = true;
            var run = world.RunWorkshop();
            Assert.Equal(WorkshopSimulationPhase.Starting, world.WorkshopPhase);
            Assert.False(world.Running);
            transport.ReleaseDispatch();
            var refusal = await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.True(refusal.Applicable);
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), refusal.Result);
            Assert.Equal(WorkshopSimulationPhase.Building, world.WorkshopPhase);
            Assert.False(world.Running);
        }
        finally { world.Free(); }
    }

    [Fact]
    public async Task ActualWorldStopsRunningOnApplicableRejectedPauseBeforeRendering()
    {
        await using var client = new HeldWorkshopClient();
        var world = RuntimeTestServices.CreateWorld();
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
            client.InstallAuthorityRevision(new(ulong.MaxValue - 1));
            var run = world.RunWorkshop();
            client.RunAck.SetResult(new(new(1), WorkshopResponseKind.Acknowledgement,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
                world.WorkshopRead with { Revision = new(ulong.MaxValue) }));
            Assert.True((await run.WaitAsync(timeout, cancellation)).Applicable);
            Assert.Equal(WorkshopSimulationPhase.Running, world.WorkshopPhase);
            Assert.True(world.Running);
            Assert.Equal(new AuthorityRevision(ulong.MaxValue), world.WorkshopRead.Revision);

            var pause = world.PlaybackWorkshop(WorkshopCommandKind.Pause);
            Assert.False(pause.IsCompleted);
            var result = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted);
            client.PauseAck.SetResult(new(new(2), WorkshopResponseKind.Acknowledgement, result,
                WorkshopSimulationPhase.Faulted, world.WorkshopRead));
            var completion = await pause.WaitAsync(timeout, cancellation);
            Assert.True(completion.Applicable);
            Assert.Equal(result, completion.Result);
            Assert.Equal(WorkshopSimulationPhase.Faulted, world.WorkshopPhase);
            Assert.Equal(WorkshopRejection.IdentityExhausted, world.AuthorityFault);
            Assert.False(world.Running);
        }
        finally { world.Free(); }
    }

    [Fact]
    public async Task ActualWorldStaysRunningOnGenuinePauseOperationRefusalBeforeRendering()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient(initialOperation: new(ulong.MaxValue - 2));
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(transport.Client));
            Assert.True((await world.RunWorkshop()).Applicable);
            Assert.Equal(WorkshopSimulationPhase.Running, world.WorkshopPhase);
            Assert.True(world.Running);
            var completion = await world.PlaybackWorkshop(WorkshopCommandKind.Pause);
            Assert.True(completion.Applicable);
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), completion.Result);
            Assert.Equal(WorkshopSimulationPhase.Running, world.WorkshopPhase);
            Assert.True(world.Running);
        }
        finally { world.Free(); }
    }

    [Fact]
    public async Task ActualWorldDoesNotReviveAfterRemovedSceneReceivesOriginalAppliedAck()
    {
        await using var client = new HeldWorkshopClient();
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
            var run = world.RunWorkshop();
            world._ExitTree();
            var original = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
                new(new(1), default, new(0), default, new(1)), new(11, 23), Cadence: new(1), Projection: new(1));
            client.RunAck.SetResult(original);
            var completion = await run;
            Assert.False(completion.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, completion.Result.Outcome);
            Assert.Equal(original, client.LastDelivery.Response);
            Assert.Equal(WorkshopSimulationPhase.Disposed, world.WorkshopPhase);
            Assert.False(world.Running);
            Assert.Empty(world.Parts);
        }
        finally { world.Free(); }
    }

    // Murdoch-2 H1 (Story 9.4b): a retired worker session is an explicit fault the Workshop already shows; the per-frame
    // UI bindings stop with it instead of throwing "Worker session is unavailable" into the engine loop every frame.
    [Theory]
    [InlineData(WorkshopTransportState.Indeterminate)]
    [InlineData(WorkshopTransportState.RecoveryBlocked)]
    public async Task ARetiredTransportStopsUiBindingsWithoutThrowing(WorkshopTransportState retired)
    {
        await using var client = new RetiringUiClient();
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
            Assert.True(world.TryUiFrame(WorkshopUiTarget.Hint, out _), "control: a Ready transport samples UI frames");
            world.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Visibility, true);
            Assert.Equal((1, 1), (client.Frames, client.Controls));
            client.TransportState = retired;
            Assert.False(world.TryUiFrame(WorkshopUiTarget.Hint, out var opacity));
            Assert.Equal(default, opacity);
            world.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Visibility, false);
            Assert.Equal((1, 1), (client.Frames, client.Controls));
        }
        finally { world.Free(); }
    }

    // Story 9R.0 (Chrome): a retired transport has already reported its fault once, as a
    // typed transport fault. The presentation that then stops, and the disposal that then reports the
    // indeterminate operations, are that same fault: each is recorded as AfterRetirement, never as a second Fault.
    [Theory]
    [InlineData(WorkshopTransportState.Indeterminate)]
    [InlineData(WorkshopTransportState.RecoveryBlocked)]
    public async Task ARetiredTransportsStoppedPresentationAndDisposalAreNotSecondFaults(WorkshopTransportState retired)
    {
        await using var client = new RetiringUiClient();
        var diagnostics = await PresentAndDispose(client, retired,
            new WorkshopTransportException(new(new(1), new(1), default, default, default), retired, new TimeoutException("unresponsive")));
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Equal(WorkshopFaultKind.AfterRetirement, diagnostic.Kind));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Site == FaultSite.Presentation && diagnostic.Detail.Contains("Worker session is unavailable", StringComparison.Ordinal));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Site == FaultSite.Disposal && diagnostic.ExceptionType == typeof(WorkshopTransportException).FullName);
    }

    // Control: on a transport that has not retired (every live state, a timed-out or backpressured one included), the same
    // failures are faults, written whole to the error stream.
    [Theory]
    [InlineData(WorkshopTransportState.Ready)]
    [InlineData(WorkshopTransportState.Backpressure)]
    [InlineData(WorkshopTransportState.TimedOut)]
    public async Task APresentationOrDisposalFailureOnALiveTransportIsAStderrFault(WorkshopTransportState live)
    {
        await using var client = new RetiringUiClient { ReadFailure = new InvalidOperationException("presentation defect") };
        var diagnostics = await PresentAndDispose(client, live,
            new WorkshopTransportException(new(new(1), new(1), default, default, default), live, new TimeoutException("late")));
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, diagnostic => Assert.Equal(WorkshopFaultKind.Fault, diagnostic.Kind));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Site == FaultSite.Presentation && diagnostic.Detail.Contains("presentation defect", StringComparison.Ordinal));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Site == FaultSite.Disposal && diagnostic.ExceptionType == typeof(WorkshopTransportException).FullName);
    }

    // Defect: nobody waits for the workers of a world that has left the page, so a failure that comes later is lost or stops the page.
    // Correct: it is recorded once, and the disposal is over without a failure of its own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADisposalThatFailsAfterTheWorldHasGoneIsRecordedAndOver(bool late)
    {
        await using var client = new RetiringUiClient();
        var world = RuntimeTestServices.CreateWorld();
        await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
        var diagnostics = world.Diagnostics;
        var workersEnd = new TaskCompletionSource();
        if (!late) workersEnd.SetResult();
        client.DisposalEnds = workersEnd.Task;
        client.DisposalFailure = new InvalidOperationException("the worker would not end");
        world._ExitTree();
        Assert.Equal(!late, world.Disposal.IsCompleted);
        world.Free();
        workersEnd.TrySetResult();
        await world.Disposal;
        client.DisposalFailure = null;
        var fault = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(diagnostics.Snapshot()));
        Assert.Equal((FaultSite.Disposal, WorkshopFaultKind.Fault), (fault.Site, fault.Kind));
        Assert.Contains("the worker would not end", fault.Detail, StringComparison.Ordinal);
    }

    // Defect: a second exit forgets the workers that the first one is still ending, so their owner goes on too early.
    // Correct: the disposal is over when all of them are.
    [Fact]
    public async Task ASecondExitStillWaitsForTheWorkersOfTheFirst()
    {
        await using var client = new RetiringUiClient();
        var world = RuntimeTestServices.CreateWorld();
        await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
        var workersEnd = new TaskCompletionSource();
        client.DisposalEnds = workersEnd.Task;
        world._ExitTree();
        world._ExitTree();
        Assert.False(world.Disposal.IsCompleted);
        workersEnd.SetResult();
        await world.Disposal;
        world.Free();
    }

    private static async Task<WorkshopFaultDiagnostic[]> PresentAndDispose(RetiringUiClient client, WorkshopTransportState state,
        Exception disposalFailure)
    {
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(client));
            client.TransportState = state;
            client.DisposalFailure = disposalFailure;
            world._Process(0);
            Assert.Equal(WorkshopSimulationPhase.Faulted, world.WorkshopPhase);
            world._ExitTree();
            return world.Diagnostics.Snapshot().Cast<WorkshopFaultDiagnostic>().ToArray();
        }
        finally { client.DisposalFailure = null; world.Free(); }
    }

    /// <summary>Mirrors BrowserWorkshopClient: UI calls and reads on a retired transport throw.</summary>
    private sealed class RetiringUiClient : IWorkshopClient
    {
        public int Frames { get; private set; }
        public int Controls { get; private set; }
        public Exception? ReadFailure { get; init; }
        public Exception? DisposalFailure { get; set; }
        public Task DisposalEnds { get; set; } = Task.CompletedTask;
        public WorkshopTransportState TransportState { get; set; } = WorkshopTransportState.Ready;
        private void Retire()
        {
            if (TransportState is WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked)
                throw new InvalidOperationException("Worker session is unavailable; its unacknowledged operations remain indeterminate.");
        }
        public WorkshopCadenceSettings Settings => WorkshopCadenceSettings.Default();
        public SimulationEpoch Epoch => new(1);
        public AuthorityRevision Revision => new(1);
        public WorkshopCommandIdentity? Pending => null;
        public IPhysicsSceneDeclaration InstalledPhysics => CompiledSceneFixture.EmptyWorkshop.Physics;
        public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls => [];
        public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible) { Retire(); Controls++; }
        public bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out CuriousContraptions.Presentation.AnimationOpacity opacity)
        { Retire(); Frames++; opacity = default; return true; }
        public System.Collections.Generic.IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical) => [];
        public void SetDeclaredVisible(GpuBodyId owner, bool visible) { }
        public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner, out System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> samples) { samples = System.Array.Empty<DeclaredPresentationSample>(); return false; }
        public System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner) => System.Array.Empty<DeclaredPresentationSample>();
        public Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
            WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null) =>
            throw new InvalidOperationException("Commands are outside this UI binding fixture.");
        public Task<WorkshopDelivery> CancelPending() => throw new InvalidOperationException("No cancellable test transport request.");
        public bool TryRead(out WorkshopResponse response)
        {
            Retire();
            if (ReadFailure is not null) throw ReadFailure;
            response = default; return false;
        }
        public bool TryPresent(ulong frame, out WorkshopPresentationSample sample) { sample = default; return false; }
        public async ValueTask DisposeAsync()
        {
            await DisposalEnds;
            if (DisposalFailure is not null) throw DisposalFailure;
        }
    }

    private sealed class HeldWorkshopClient : IWorkshopClient
    {
        private static readonly RuntimeSessionId Session = new(11, 23);
        private readonly WorkshopClientCursor _cursor = new(Session);
        private bool _disposed;
        private ulong _sequence;
        public TaskCompletionSource<WorkshopResponse> RunAck { get; } = new();
        public TaskCompletionSource<WorkshopResponse> PauseAck { get; } = new();
        public WorkshopResponse? NextRead { get; set; }
        private bool _readAdmitted;
        public WorkshopDelivery LastDelivery { get; private set; }
        public SimulationEpoch Epoch => _cursor.Epoch;
        public AuthorityRevision Revision => _cursor.Revision;
        public WorkshopCommandIdentity? Pending => null;
        public WorkshopCadenceSettings Settings => WorkshopCadenceSettings.Default();
        public WorkshopTransportState TransportState => WorkshopTransportState.Ready;
        public IPhysicsSceneDeclaration InstalledPhysics => CompiledSceneFixture.EmptyWorkshop.Physics;
        public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls => [];
        public async Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
            WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
        {
            WorkshopNativePreparation.Validate(kind, construction, beforeConstruct);
            var scene = construction is { } authored ? CompiledSceneFixture.Compile(authored) : null;
            WorkshopNativePreparation.Stage(scene, beforeConstruct);
            var command = new WorkshopCommand(new(++_sequence), kind, Epoch, Revision, scene, target, Session: Session, Cadence: new(1), Projection: new(1));
            var dispatched = _cursor.ReadOrder;
            WorkshopResponse response;
            if (kind is WorkshopCommandKind.Run or WorkshopCommandKind.Pause)
            {
                response = await (kind == WorkshopCommandKind.Run ? RunAck.Task : PauseAck.Task);
                response = response with { Session = Session, Cadence = new(1),                    Projection = new(response.Read.Epoch.Value), SourcePulse = new(response.Read.Tick.Value) };
            }
            else if (kind == WorkshopCommandKind.Reset) response = CommitReset(command.Sequence);
            else throw new ArgumentException("Unexpected test transport command.");
            var prepared = _cursor.PrepareAcknowledgement(command, response, dispatched, _disposed);
            _cursor.Commit(prepared);
            LastDelivery = new(response, prepared.Applicable);
            return LastDelivery;
        }
        private WorkshopResponse CommitReset(CommandSequence sequence)
        {
            var epoch = new SimulationEpoch(Epoch.Value + 1);
            var endpoint = new WorkshopResponse(sequence, WorkshopResponseKind.Acknowledgement,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
                new(epoch, default, new(0), default, new(Revision.Value + 1)),
                Session, Cadence: new(1), Projection: new(epoch.Value));
            _cursor.Commit(_cursor.PrepareInstallation(endpoint));
            return endpoint;
        }
        public void InstallAuthorityRevision(AuthorityRevision revision)
        {
            var endpoint = new WorkshopResponse(default, WorkshopResponseKind.Acknowledgement,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
                new(Epoch, default, default, default, revision), Session);
            _cursor.Commit(_cursor.PrepareInstallation(endpoint));
        }

        public void AdmitPendingRead()
        {
            var next = NextRead ?? throw new InvalidOperationException("No pending read.");
            // The real client installs the message of a Run's end; it admits a tick as the next read.
            var tick = next.Kind == WorkshopResponseKind.Read;
            var response = next with
                { Session = Session, Publication = tick ? new(_cursor.ReadOrder + 1) : default, Cadence = new(1), Projection = new(1), SourcePulse = new(next.Read.Tick.Value) };
            var prepared = tick ? _cursor.PrepareRead(response) : _cursor.PrepareInstallation(response);
            Assert.True(prepared.Applicable);
            _cursor.Commit(prepared); NextRead = response; _readAdmitted = true;
        }
        public bool TryRead(out WorkshopResponse response)
        {
            response = default;
            if (NextRead is null) return false;
            if (!_readAdmitted) AdmitPendingRead();
            response = NextRead!.Value; NextRead = null; _readAdmitted = false;
            return true;
        }
        public bool TryPresent(ulong frame, out WorkshopPresentationSample sample) { sample = default; return false; }
        public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible) => throw new InvalidOperationException("UI control is outside this held read/ACK fixture.");
        public bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out CuriousContraptions.Presentation.AnimationOpacity opacity) { opacity = default; return false; }
        public System.Collections.Generic.IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical) => [];
        public void SetDeclaredVisible(GpuBodyId owner, bool visible) { }
        public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner, out System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> samples) { samples = System.Array.Empty<DeclaredPresentationSample>(); return false; }
        public System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner) => System.Array.Empty<DeclaredPresentationSample>();
        public Task<WorkshopDelivery> CancelPending() => throw new InvalidOperationException("No cancellable test transport request.");
        public ValueTask DisposeAsync() { _disposed = true; return ValueTask.CompletedTask; }
    }
}
