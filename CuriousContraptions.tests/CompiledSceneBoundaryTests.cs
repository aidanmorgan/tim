using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

public sealed class CompiledSceneBoundaryTests
{
    public enum ImpulseField { Peak, Visibility, Timing }

    [Theory]
    [InlineData(ImpulseField.Peak)]
    [InlineData(ImpulseField.Visibility)]
    [InlineData(ImpulseField.Timing)]
    public async Task ImpulseChoicesRejectMissingDuplicateAndInactiveAuthoringAndMissingWireLanes(ImpulseField field)
    {
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bumper"), new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f)));
        await using var h = await WorkshopIntegrationHarness.Building(construction);
        var entry = DeclaredPhysics.Of(new("bumper"));
        var original = entry.Presentation.Bindings[0];
        entry = entry with { Presentation = entry.Presentation with { Bindings = [original] } };
        Assert.Empty(CuriousContraptions.Bundle.BundleValidator.Validate([new("Bumper", entry)]));
        var fieldName = field switch
        {
            ImpulseField.Peak => "ImpulsePeak", ImpulseField.Visibility => "ImpulseVisibility",
            ImpulseField.Timing => "ImpulseTiming", _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        var json = CuriousContraptions.Bundle.BundleSchema.WriteEntries([entry]);
        Assert.Single(CuriousContraptions.Bundle.BundleSchema.Read(json).Elements);
        var tree = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var binding = tree["Elements"]![0]!["Presentation"]!["Bindings"]![0]!.AsObject();
        var authoredValue = binding[fieldName]!.ToJsonString();
        binding.Remove(fieldName);
        var missing = CuriousContraptions.Bundle.BundleSchema.Read(tree.ToJsonString()).Elements[0];
        Assert.NotEmpty(CuriousContraptions.Bundle.BundleValidator.Validate([new("Bumper", missing)]));
        binding[fieldName] = 999;
        Assert.Throws<System.Text.Json.JsonException>(() => CuriousContraptions.Bundle.BundleSchema.Read(tree.ToJsonString()));
        binding[fieldName] = "UndefinedChoice";
        Assert.Throws<System.Text.Json.JsonException>(() => CuriousContraptions.Bundle.BundleSchema.Read(tree.ToJsonString()));
        var duplicate = json.Replace($"\"{fieldName}\":", $"\"{fieldName}\": {authoredValue}, \"{fieldName}\":", StringComparison.Ordinal);
        Assert.Throws<System.Text.Json.JsonException>(() => CuriousContraptions.Bundle.BundleSchema.Read(duplicate));
        var inactive = original with { Curve = PresentationCurve.SmoothStep, Overlap = PresentationOverlap.Replace,
            ImpulsePeak = null, ImpulseVisibility = null, ImpulseTiming = null };
        inactive = field switch
        {
            ImpulseField.Peak => inactive with { ImpulsePeak = original.ImpulsePeak },
            ImpulseField.Visibility => inactive with { ImpulseVisibility = original.ImpulseVisibility },
            ImpulseField.Timing => inactive with { ImpulseTiming = original.ImpulseTiming },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        Assert.NotEmpty(CuriousContraptions.Bundle.BundleValidator.Validate(
            [new("Bumper", entry with { Presentation = entry.Presentation with { Bindings = [inactive] } })]));

        var command = h.Command(WorkshopCommandKind.Construct, construction with { Revision = new(3) });
        var compiled = command.Scene!;
        var declarationValue = compiled.Presentation[0].Declaration;
        var missingValue = field switch
        {
            ImpulseField.Peak => declarationValue with { ImpulsePeak = null },
            ImpulseField.Visibility => declarationValue with { ImpulseVisibility = null },
            ImpulseField.Timing => declarationValue with { ImpulseTiming = null },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        RefusesImpulseDeclaration(compiled, missingValue);
        var inactiveValue = declarationValue with { Curve = PresentationCurve.SmoothStep, Overlap = PresentationOverlap.Replace,
            ImpulsePeak = null, ImpulseVisibility = null, ImpulseTiming = null };
        inactiveValue = field switch
        {
            ImpulseField.Peak => inactiveValue with { ImpulsePeak = declarationValue.ImpulsePeak },
            ImpulseField.Visibility => inactiveValue with { ImpulseVisibility = declarationValue.ImpulseVisibility },
            ImpulseField.Timing => inactiveValue with { ImpulseTiming = declarationValue.ImpulseTiming },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        RefusesImpulseDeclaration(compiled, inactiveValue);
        var invalidValue = field switch
        {
            ImpulseField.Peak => declarationValue with { ImpulsePeak = new(.25f) },
            ImpulseField.Visibility => declarationValue with { ImpulseVisibility = (AnimationImpulseVisibility)255 },
            ImpulseField.Timing => declarationValue with { ImpulseTiming = (AnimationImpulseTiming)255 },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        RefusesImpulseDeclaration(compiled, invalidValue);
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        Assert.NotNull(WorkshopWireFlatBuffers.DecodeCommand(bytes).Scene);
        var buffer = new ByteBuffer(bytes);
        var scene = Child(new Table(4 + buffer.GetInt(4), buffer), WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        var declaration = Child(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("presentation"))[0], WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("declaration"));
        var fieldOffset = WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>(field switch
        {
            ImpulseField.Peak => "impulse_peak",
            ImpulseField.Visibility => "impulse_visibility",
            ImpulseField.Timing => "impulse_timing",
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        });
        Assert.NotEqual(0, declaration.__offset(fieldOffset));
        var vtable = declaration.bb_pos - buffer.GetInt(declaration.bb_pos);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(vtable + fieldOffset), 0);
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes));
        var inactiveBytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        var inactiveBuffer = new ByteBuffer(inactiveBytes);
        var inactiveScene = Child(new Table(4 + inactiveBuffer.GetInt(4), inactiveBuffer), WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        var inactiveDeclaration = Child(Rows(inactiveScene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("presentation"))[0], WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("declaration"));
        BinaryPrimitives.WriteUInt32LittleEndian(inactiveBytes.AsSpan(Slot(inactiveDeclaration, WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>("curve"))), (uint)PresentationCurve.SmoothStep);
        BinaryPrimitives.WriteUInt32LittleEndian(inactiveBytes.AsSpan(Slot(inactiveDeclaration, WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>("overlap"))), (uint)PresentationOverlap.Replace);
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(inactiveBytes));
    }

    [Theory]
    [InlineData(ImpulseField.Visibility, 3u)]
    [InlineData(ImpulseField.Visibility, 256u)]
    [InlineData(ImpulseField.Visibility, uint.MaxValue)]
    [InlineData(ImpulseField.Timing, 3u)]
    [InlineData(ImpulseField.Timing, 256u)]
    [InlineData(ImpulseField.Timing, uint.MaxValue)]
    public async Task UndefinedImpulseChoicesRefuseBeforeNarrowing(ImpulseField field, uint encoded)
    {
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bumper"), new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f)));
        await using var h = await WorkshopIntegrationHarness.Building(construction);
        var command = h.Command(WorkshopCommandKind.Construct, construction with { Revision = new(3) });
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        Assert.NotNull(WorkshopWireFlatBuffers.DecodeCommand(bytes).Scene);
        var buffer = new ByteBuffer(bytes);
        var scene = Child(new Table(4 + buffer.GetInt(4), buffer), WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        var declaration = Child(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("presentation"))[0], WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("declaration"));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(Slot(declaration,
            WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>(
                field == ImpulseField.Visibility ? "impulse_visibility" : "impulse_timing"))), encoded);
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes));
    }


    private static void RefusesImpulseDeclaration(ICompiledScene scene, CompiledPresentationBinding invalid)
    {
        var tracks = scene.Presentation.ToArray();
        tracks[0] = tracks[0] with { Declaration = invalid };
        Assert.Throws<ArgumentException>(() => RuntimeTestServices.Core.CreateScene(scene.Identity, scene.Revision,
            scene.Settings, scene.Physics, scene.Activation, tracks, scene.Owners, scene.RunControls, scene.MechanicalLinks));
    }

    public enum Defect { UnknownMotion, NarrowedMotion, NonfiniteMass, ForeignColliderBody, ForeignTrigger, WrongSubsteps }

    private static WorkshopConstruction Construction => new(new(2), WorkshopCadenceSettings.Default(), new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1)));



    [Theory]
    [InlineData(32760, false)]
    [InlineData(32768, true)]
    public void VtableFieldOffsetsRetainTheirUnsignedRange(int padding, bool aboveSignedRange)
    {
        var builder = new FlatBufferBuilder(padding + 256);
        CuriousContraptions.Wire.CapabilityVector3Record.StartCapabilityVector3Record(builder);
        CuriousContraptions.Wire.CapabilityVector3Record.AddX(builder, 4f);
        builder.Pad(padding);
        var record = CuriousContraptions.Wire.CapabilityVector3Record.EndCapabilityVector3Record(builder);
        builder.FinishSizePrefixed(record.Value, "VEC3");
        var bytes = builder.SizedByteArray();
        var buffer = new ByteBuffer(bytes);
        var table = 4 + buffer.GetInt(4);
        var vtable = table - buffer.GetInt(table);
        var xOffset = WireSchemaLayout.VtableOffset<Wire.CapabilityVector3Record>("x");
        var relative = buffer.GetUshort(vtable + xOffset);
        Assert.Equal(aboveSignedRange, relative > short.MaxValue);
        Assert.Equal(table + relative, Table.__offset(xOffset, bytes.Length - table, buffer));
        Assert.True(new Verifier(buffer).VerifyBuffer("VEC3", true,
            CuriousContraptions.Wire.CapabilityVector3RecordVerify.Verify));
        buffer.Position = 4;
        Assert.Equal(4f, CuriousContraptions.Wire.CapabilityVector3Record.GetRootAsCapabilityVector3Record(buffer).X);

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(vtable + xOffset), ushort.MaxValue);
        Assert.False(new Verifier(new ByteBuffer(bytes)).VerifyBuffer("VEC3", true,
            CuriousContraptions.Wire.CapabilityVector3RecordVerify.Verify));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32768)]
    [InlineData(65536)]
    public void CompiledFramesPreserveRequiredTablesBeyondSignedShortPositions(int padding)
    {
        var scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction, new(101, 206), new(7));
        var builder = new FlatBufferBuilder(1024);
        var installation = WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene);
        // Valid unreachable data places the referenced installation on either side of the old signed-short boundary.
        CuriousContraptions.Wire.WorkshopCommand.CreateSessionVector(builder, new byte[padding]);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength];
        new RuntimeSessionId(101, 206).WriteTo(sessionBytes);
        var session = CuriousContraptions.Wire.WorkshopCommand.CreateSessionVector(builder, sessionBytes);
        CuriousContraptions.Wire.WorkshopCommand.StartWorkshopCommand(builder);
        CuriousContraptions.Wire.WorkshopCommand.AddSequence(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddKind(builder, CuriousContraptions.Wire.CommandKind.Construct);
        CuriousContraptions.Wire.WorkshopCommand.AddEpoch(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddRevision(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddRevisionKind(builder, (uint)ExpectedRevisionKind.Exact);
        CuriousContraptions.Wire.WorkshopCommand.AddSession(builder, session);
        CuriousContraptions.Wire.WorkshopCommand.AddCadence(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddProjection(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddScene(builder, installation);
        builder.FinishSizePrefixed(CuriousContraptions.Wire.WorkshopCommand.EndWorkshopCommand(builder).Value,
            WorkshopWireFlatBuffers.FileIdentifier(CuriousContraptions.Wire.WireRootIdentifier.WorkshopCommand));
        var bytes = builder.SizedByteArray();
        var buffer = new ByteBuffer(bytes);
        var root = new Table(4 + buffer.GetInt(4), buffer);
        var table = Child(root, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        var vtable = table.bb_pos - buffer.GetInt(table.bb_pos);
        Assert.Equal(padding > 0, vtable > short.MaxValue);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(bytes).Scene!;
        Assert.Equal(new CompiledSceneId(7), decoded.Identity);
        Assert.Equal(new GpuBodyId[] { new(1), new(2) }, decoded.Owners.OrderBy(owner => owner.Value));
        Assert.Equal(scene.Physics.Bodies.ToArray(), decoded.Physics.Bodies.ToArray());

        // A malformed required settings reference at the same byte position must still refuse.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(Slot(table, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("settings"))), uint.MaxValue);
        Assert.Equal(WireFaultReason.VerifierRejected,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes)).Reason);
    }

    [Theory]
    [InlineData(Defect.UnknownMotion)]
    [InlineData(Defect.NarrowedMotion)]
    [InlineData(Defect.NonfiniteMass)]
    [InlineData(Defect.ForeignColliderBody)]
    [InlineData(Defect.ForeignTrigger)]
    [InlineData(Defect.WrongSubsteps)]
    public async Task MalformedCompiledCapabilitiesRefuseBeforeDispatchAndLeaveInstalledWorldUsable(Defect defect)
    {
        await using var world = await WorkshopIntegrationHarness.Building(Construction);
        var before = world.Committed;
        var command = world.Command(WorkshopCommandKind.Construct, Construction with { Revision = new(3) });
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        var admitted = WorkshopWireFlatBuffers.DecodeCommand(bytes).Scene!;
        Assert.Equal(new GpuBodyId(1), admitted.Physics.Bodies.ToArray().Single(body => body.Motion == RigidMotionKind.Dynamic).Id);
        Assert.Single(admitted.Activation.Nodes.ToArray());
        Mutate(bytes, defect);
        var refusal = Assert.Throws<WireFaultException>(() => world.Router.Dispatch(bytes));
        Assert.Equal(WireFaultReason.OutOfRange, refusal.Reason);
        Assert.Equal(before, world.Committed);
        // The refused request did not consume a sequence or partially install its candidate.
        await world.Run();
        await world.Advance(2);
        Assert.Equal(2UL, world.Committed.Tick.Value);
        Assert.True(world.Committed.Bodies.TryGet(new(1), out var ball));
        Assert.True(ball.Body.Local.Y < before.Bodies[0].Body.Local.Y);
        await world.Reset();
        Assert.Equal(before.Bodies[0].Body.Local, world.Committed.Bodies[0].Body.Local);
    }

    [Fact]
    public async Task MainCompilerRefusesAnInitialHollowOverlapWithoutDispatchOrWorldChange()
    {
        using var host = new WorkshopActivationAnimationTests.NativeClient();
        var settings = WorkshopCadenceSettings.Default();
        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"), new(2), 0, 3, 0, 0, 0, 0, 1);
        var valid = new WorkshopConstruction(new(2), settings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1), pipe));
        await host.Construct(valid);
        var port = host.Client.Observation;
        var before = port.Query(port.Session, WorkshopObservationQuery.Committed).Value;
        var receipts = port.Receipts(port.Session, default).Value!.Length;
        var invalid = new WorkshopConstruction(new(3), settings, new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 3.65f, 0, 0, 0, 0, 1), pipe));
        var refusal = await Assert.ThrowsAsync<WorkshopEditRejectedException>(() =>
            host.Client.Execute(WorkshopCommandKind.Construct, invalid));
        Assert.Equal(WorkshopEditRejection.InitialOverlap, refusal.Reason);
        Assert.False(string.IsNullOrWhiteSpace(refusal.Message));
        Assert.Equal(receipts, port.Receipts(port.Session, default).Value!.Length);
        Assert.Equal(before, port.Query(port.Session, WorkshopObservationQuery.Committed).Value);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await host.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        await host.Advance(2);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await host.Client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
    }



    public enum SourceTrackDefect { UnknownSource, ForeignOwner, WrongCapacity }

    [Theory]
    [InlineData(SourceTrackDefect.UnknownSource)]
    [InlineData(SourceTrackDefect.ForeignOwner)]
    [InlineData(SourceTrackDefect.WrongCapacity)]
    public async Task MalformedSourceTracksRefuseAtomicallyAtCompiledAndWireBoundaries(SourceTrackDefect defect)
    {
        // Equal capacities make the foreign-source case discriminate owner validation itself.
        var first = PlacedParts.Battery(new(9), -3, 1, 0, capacity: 900f);
        var second = PlacedParts.Battery(new(2), 3, 1, 0, capacity: 900f);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(first, second));
        await using var world = await WorkshopIntegrationHarness.Building(construction);
        var before = world.Committed;
        var original = world.Simulation.Scene;
        var tracks = original.Presentation.ToArray();
        var index = Array.FindIndex(tracks, track => track.Owner == first.Id);
        Assert.NotEqual(-1, index);
        var source = construction.Instances.Identities[second.Id].Supply[new("source")].Source;
        var invalid = defect switch
        {
            SourceTrackDefect.UnknownSource => tracks[index] with { Source = new(ulong.MaxValue) },
            SourceTrackDefect.ForeignOwner => tracks[index] with { Source = source },
            SourceTrackDefect.WrongCapacity => tracks[index] with { SourceCapacity = 1800f },
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        tracks[index] = invalid;
        Assert.Throws<ArgumentException>(() => new WorkshopCompiledScene(original.Identity, original.Revision,
            original.Settings, original.Physics, original.Activation, tracks, original.Owners, original.RunControls));

        var request = WorkshopWireFlatBuffers.EncodeCommand(world.Command(WorkshopCommandKind.Construct, construction));
        var response = WorkshopWireFlatBuffers.EncodeResponse(world.Latest with { Scene = original });
        Assert.Equal(900f, WorkshopWireFlatBuffers.DecodeCommand(request).Scene!.Presentation[index].SourceCapacity);
        Assert.Equal(900f, WorkshopWireFlatBuffers.DecodeResponse(response).Scene!.Presentation[index].SourceCapacity);
        Poison(request, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        Poison(response, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"));
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => world.Router.Dispatch(request)).Reason);
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(response)).Reason);
        Assert.Same(original, world.Simulation.Scene);
        Assert.Equal((before.Epoch, before.Tick, before.Revision), (world.Committed.Epoch, world.Committed.Tick, world.Committed.Revision));
        NoFixedCapacityTests.AssertSameState(before, world.Committed, "malformed source track");
        await world.Run();
        await world.Advance(2);
        Assert.Equal(2UL, world.Committed.Tick.Value);
        await world.Reset();
        NoFixedCapacityTests.AssertSameState(before, world.Committed, "Reset after malformed source track");

        void Poison(byte[] bytes, int sceneField)
        {
            var buffer = new ByteBuffer(bytes);
            var root = new Table(4 + buffer.GetInt(4), buffer);
            var track = Rows(Child(root, sceneField), WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("presentation"))[index];
            if (defect == SourceTrackDefect.WrongCapacity)
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(track, WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("source_capacity"))), invalid.SourceCapacity);
            else BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(track, WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("source"))), invalid.Source.Value);
            var decoded = new CuriousContraptions.Wire.CompiledPresentationRecord().__assign(track.bb_pos, buffer);
            Assert.Equal(invalid.Source.Value, decoded.Source);
            Assert.Equal(invalid.SourceCapacity, decoded.SourceCapacity);
        }
    }

    public enum PresentationDefect { NonfiniteFrom, MissingSocket, UnsupportedCurve, IncompatibleDriver, InvalidElectricalSocket, MissingMapping, UnknownMapping, IncompatibleMapping, RetiredDriver, SocketInputWithoutSocket }

    [Theory]
    [InlineData(PresentationDefect.MissingMapping)]
    [InlineData(PresentationDefect.UnknownMapping)]
    [InlineData(PresentationDefect.IncompatibleMapping)]
    [InlineData(PresentationDefect.InvalidElectricalSocket)]
    [InlineData(PresentationDefect.NonfiniteFrom)]
    [InlineData(PresentationDefect.MissingSocket)]
    [InlineData(PresentationDefect.UnsupportedCurve)]
    [InlineData(PresentationDefect.IncompatibleDriver)]
    [InlineData(PresentationDefect.RetiredDriver)]
    [InlineData(PresentationDefect.SocketInputWithoutSocket)]
    public async Task MalformedPresentationRefusesAtCommandAndResponseBoundaries(PresentationDefect defect)
    {
        var retiredDriver = defect == PresentationDefect.RetiredDriver;
        // Event has wire code zero and a socket's input position zero, so these fixtures write every default-valued slot.
        var everyField = retiredDriver || defect == PresentationDefect.SocketInputWithoutSocket;
        var clockOwner = new GpuBodyId(5);
        var construction = Construction with { Instances = new(
            Construction.Instances[0], Construction.Instances[1],
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("counter"), new(3), 4, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("both_gate"), new(4), -4, 3, 0, 0, 0, 0, 1)) };
        if (retiredDriver)
            construction = construction with { Instances = new([.. construction.Instances,
                PlacedParts.Clock(clockOwner, 0, 3, 4, 0, 0, 0, 1, 1f)]) };
        await using var world = await WorkshopIntegrationHarness.Building(construction);
        var before = world.Committed;
        var original = world.Simulation.Scene;
        var tracks = original.Presentation.ToArray();
        Assert.NotEmpty(tracks);
        var driver = defect switch
        {
            PresentationDefect.InvalidElectricalSocket or PresentationDefect.SocketInputWithoutSocket => PresentationDriver.CommittedElectricalSocket,
            PresentationDefect.RetiredDriver => PresentationDriver.Event,
            _ => PresentationDriver.CommittedCount
        };
        var trackIndex = Array.FindIndex(tracks, track => track.Declaration.Driver == driver &&
            (!retiredDriver || track.Owner == clockOwner && track.Declaration.Event == SimulationEventKind.TriggerActivated &&
                track.Declaration.Property == PresentationProperty.AlbedoRed));
        Assert.NotEqual(-1, trackIndex);
        var scene = original;
        if (!retiredDriver)
        {
            tracks[trackIndex] = tracks[trackIndex] with { Declaration = tracks[trackIndex].Declaration with { From = .25f } };
            scene = new WorkshopCompiledScene(original.Identity, original.Revision, original.Settings,
                original.Physics, original.Activation, tracks, original.Owners, original.RunControls);
        }
        var request = everyField ? CommandWithEveryField(scene) :
            WorkshopWireFlatBuffers.EncodeCommand(world.Command(WorkshopCommandKind.Construct, construction) with { Scene = scene });
        var endpoint = world.Latest with { Scene = scene };
        var response = everyField
            ? WorkshopWireFlatBuffers.EncodeResponse(endpoint, new FlatBufferBuilder(1024) { ForceDefaults = true })
            : WorkshopWireFlatBuffers.EncodeResponse(endpoint);
        Assert.Equal(tracks[trackIndex], WorkshopWireFlatBuffers.DecodeCommand(request).Scene!.Presentation[trackIndex]);
        Assert.Equal(tracks[trackIndex], WorkshopWireFlatBuffers.DecodeResponse(response).Scene!.Presentation[trackIndex]);
        Poison(request, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        Poison(response, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"));
        var refusals = new[]
        {
            Assert.Throws<WireFaultException>(() => world.Router.Dispatch(request)),
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(response))
        };
        Assert.All(refusals, refusal => Assert.Equal(WireFaultReason.OutOfRange, refusal.Reason));
        // The socket's own rule refuses, not the driver's need of a socket that would also refuse once the socket reads absent: the
        // binding's socket is decoded before the binding is built (failure: an input position without its socket admitted).
        if (defect == PresentationDefect.SocketInputWithoutSocket)
            Assert.All(refusals, refusal => Assert.Equal("A socket input position requires its socket.", refusal.InnerException!.Message));
        Assert.Same(original, world.Simulation.Scene);
        Assert.Equal((before.Epoch, before.Tick, before.Revision), (world.Committed.Epoch, world.Committed.Tick, world.Committed.Revision));
        Assert.Equal(before.Bodies.Count, world.Committed.Bodies.Count);
        for (var index = 0; index < before.Bodies.Count; index++)
        {
            Assert.Equal(before.Bodies[index].Body.Local, world.Committed.Bodies[index].Body.Local);
            Assert.Equal(before.Bodies[index].Body.Velocity, world.Committed.Bodies[index].Body.Velocity);
        }
        await world.Run();
        await world.Advance(2);
        Assert.True(world.Committed.Bodies[0].Body.Local.Y < before.Bodies[0].Body.Local.Y);
        await world.Reset();
        Assert.Equal(before.Bodies[0].Body.Local, world.Committed.Bodies[0].Body.Local);

        void Poison(byte[] bytes, int sceneField)
        {
            var buffer = new ByteBuffer(bytes);
            var root = new Table(4 + buffer.GetInt(4), buffer);
            var binding = Child(Rows(Child(root, sceneField), WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("presentation"))[trackIndex], WireSchemaLayout.VtableOffset<Wire.CompiledPresentationRecord>("declaration"));
            var fields = new CuriousContraptions.Wire.CapabilityPresentationBindingRecord().__assign(binding.bb_pos, buffer);
            Assert.Equal((uint)tracks[trackIndex].Declaration.Mapping, fields.Mapping);
            Assert.Equal((uint)tracks[trackIndex].Declaration.Driver, fields.Driver);
            Assert.Equal(tracks[trackIndex].Declaration.From, fields.From);
            switch (defect)
            {
                case PresentationDefect.MissingMapping:
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(binding.bb_pos - buffer.GetInt(binding.bb_pos) + WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>("mapping")), 0);
                    Assert.Equal(0U, fields.Mapping); break;
                case PresentationDefect.UnknownMapping:
                    Write("mapping", uint.MaxValue); Assert.Equal(uint.MaxValue, fields.Mapping); break;
                case PresentationDefect.IncompatibleMapping:
                    Write("mapping", (uint)CuriousContraptions.Abstractions.PresentationValueMapping.SineCyclesToUnit);
                    Assert.Equal((uint)CuriousContraptions.Abstractions.PresentationValueMapping.SineCyclesToUnit, fields.Mapping); break;
                case PresentationDefect.InvalidElectricalSocket:
                    Write("socket", (uint)CuriousContraptions.Abstractions.PortRole.ActivationIn);
                    Assert.Equal((uint)CuriousContraptions.Abstractions.PortRole.ActivationIn, fields.Socket); break;
                case PresentationDefect.SocketInputWithoutSocket:
                    Write("socket_input", 1);
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(binding.bb_pos - buffer.GetInt(binding.bb_pos) + WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>("socket")), 0);
                    Assert.Null(fields.Socket);
                    Assert.Equal(1U, fields.SocketInput); break;
                case PresentationDefect.NonfiniteFrom:
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(binding, WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>("from"))), float.NaN);
                    Assert.True(float.IsNaN(fields.From)); break;
                case PresentationDefect.MissingSocket:
                    Write("driver", (uint)CuriousContraptions.Abstractions.PresentationDriver.CommittedElectricalSocket);
                    Assert.Equal((uint)CuriousContraptions.Abstractions.PresentationDriver.CommittedElectricalSocket, fields.Driver); break;
                case PresentationDefect.UnsupportedCurve:
                    Write("curve", (uint)CuriousContraptions.Abstractions.PresentationCurve.SineSquaredPulse);
                    Assert.Equal((uint)CuriousContraptions.Abstractions.PresentationCurve.SineSquaredPulse, fields.Curve); break;
                case PresentationDefect.IncompatibleDriver:
                    Write("driver", (uint)CuriousContraptions.Abstractions.PresentationDriver.CommittedOscillatorPhase);
                    Assert.Equal((uint)CuriousContraptions.Abstractions.PresentationDriver.CommittedOscillatorPhase, fields.Driver); break;
                case PresentationDefect.RetiredDriver:
                    Write("driver", 4);
                    Assert.Equal(4U, fields.Driver); break;
                default: throw new ArgumentOutOfRangeException(nameof(defect));
            }
            void Write(string field, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(
                bytes.AsSpan(Slot(binding, WireSchemaLayout.VtableOffset<Wire.CapabilityPresentationBindingRecord>(field))), value);
        }
    }

    [Fact]
    public void PresentationDriverWireCodesKeepTheRetiredSlotUndefined()
    {
        (PresentationDriver Driver, uint Code)[] canonical =
        [
            (PresentationDriver.Event, 0), (PresentationDriver.CommittedActivation, 1),
            (PresentationDriver.CommittedCount, 2), (PresentationDriver.CommittedOscillatorPhase, 3),
            (PresentationDriver.CommittedTimerProgress, 5), (PresentationDriver.CommittedTimerPhase, 6),
            (PresentationDriver.CommittedSupply, 7), (PresentationDriver.CommittedCharge, 8),
            (PresentationDriver.CommittedActuatorDrive, 9), (PresentationDriver.CommittedContactLoadPhase, 10),
            (PresentationDriver.CommittedActuatorState, 11), (PresentationDriver.CommittedTimerRemaining, 12),
            (PresentationDriver.CommittedTimerActive, 13), (PresentationDriver.CommittedElectricalSocket, 14),
            (PresentationDriver.CommittedWheelAngle, 15), (PresentationDriver.CommittedSurfaceDeflection, 16),
            (PresentationDriver.CommittedTransmissionClosure, 17), (PresentationDriver.CommittedTransmissionPhase, 18),
            (PresentationDriver.CommittedRevoluteAngle, 19), (PresentationDriver.CommittedPrismaticPhase, 20),
            (PresentationDriver.CommittedRetentionReleased, 21), (PresentationDriver.CommittedStoredFraction, 22),
            (PresentationDriver.CommittedFiniteWorkState, 23), (PresentationDriver.CommittedGasRadius, 24),
            (PresentationDriver.CommittedFlowSpeed, 25), (PresentationDriver.CommittedContactClosed, 26)
        ];
        Assert.Equal(canonical, Enum.GetValues<PresentationDriver>().Select(driver => (driver, (uint)driver)));
    }

    private static WorkshopConstruction LeverConstruction => new(new(2), WorkshopCadenceSettings.Default(), new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("impact_lever"), new(1), 0, 3, 0, 0, 0, 0, 1)));

    private static WorkshopCommand Construct(ICompiledScene scene) =>
        new(new(1), WorkshopCommandKind.Construct, new(1), default, scene, Session: new(101, 206), Cadence: new(1), Projection: new(1));

    // Story 10.3a: a compiled revolute crosses the command wire with every field. The lever's own row leaves stiffness, damping and
    // collision at zero and both frames at the identity, so the row is varied in each of those fields; a codec that dropped or
    // swapped any one decodes a different declaration. Story 10.3b: the friction torque is varied from the lever's 2 N m to a value no
    // other field carries.
    [Fact]
    public void EveryRevoluteFieldCrossesTheCommandWire()
    {
        var compiled = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, LeverConstruction, new(101, 206), new(7));
        var physics = compiled.Physics;
        var varied = Assert.Single(physics.Revolutes.ToArray()) with
        {
            FrameA = new(new(.05f, -.02f, .01f), System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, .3f)),
            FrameB = new(new(-.04f, .03f, -.02f), System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, -.2f)),
            Lower = -.4f,
            Upper = .45f,
            Stiffness = 40f,
            Damping = 2f,
            FrictionTorque = 3.5f,
            Collision = ConnectedCollision.Enabled
        };
        var scene = new WorkshopCompiledScene(compiled.Identity, compiled.Revision, compiled.Settings,
            new PhysicsSceneDeclaration(physics.Document, physics.NextIdentity + 1, physics.Bodies, physics.Colliders, physics.Materials,
                physics.Sensors, physics.Guides, physics.Triggers, physics.ContactWorks, physics.OrientationSensors,
                physics.Electrical.Sources.ToArray(), physics.Electrical.Bindings.ToArray(), physics.Prismatics,
                physics.SupplyGraph.Nodes.ToArray(), physics.SupplyGraph.Edges.ToArray(), physics.ContactLoadSensors, physics.PrismaticDrives,
                physics.TensileSpans, revolutes: [varied]),
            compiled.Activation, compiled.Presentation, compiled.Owners, compiled.RunControls);

        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(Construct(scene))).Scene!;

        Assert.Equal([varied], decoded.Physics.Revolutes.ToArray());
    }

    // Story 10.3a: the lever's compiled hinge row reaches the decoded scene unchanged, the row the running world installs.
    [Fact]
    public void TheCompiledLeverHingeRoundTripsUnchanged()
    {
        var compiled = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, LeverConstruction, new(101, 206), new(7));

        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(Construct(compiled))).Scene!;

        Assert.Equal(Assert.Single(compiled.Physics.Revolutes.ToArray()), Assert.Single(decoded.Physics.Revolutes.ToArray()));
    }

    // Story 10.3a control: a construction without a hinge decodes with no revolutes, and its bodies, colliders and prismatics are the
    // compiled ones.
    [Fact]
    public void AConstructionWithoutAHingeCrossesTheWireWithNoRevolutesAndItsOtherTablesIntact()
    {
        var compiled = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction, new(101, 206), new(7));

        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(Construct(compiled))).Scene!;

        Assert.Empty(decoded.Physics.Revolutes.ToArray());
        Assert.Equal(compiled.Physics.Bodies.ToArray(), decoded.Physics.Bodies.ToArray());
        Assert.Equal(compiled.Physics.Colliders.ToArray(), decoded.Physics.Colliders.ToArray());
        Assert.Equal(compiled.Physics.Prismatics.ToArray(), decoded.Physics.Prismatics.ToArray());
    }

    public enum RevoluteDefect { LimitOrder, UnadmittedBody, NegativeFrictionTorque, NaNFrictionTorque, InfiniteFrictionTorque, NegativeInfiniteFrictionTorque }

    // Story 10.3a: a revolute row whose lower limit is not below its upper limit, or whose body is not in the scene, is refused at
    // both decode boundaries that carry a compiled scene, and the refused command leaves the installed lever world unchanged.
    // Story 10.3b: so is a row whose friction torque is negative, NaN, +infinity or -infinity.
    [Theory]
    [InlineData(RevoluteDefect.LimitOrder)]
    [InlineData(RevoluteDefect.UnadmittedBody)]
    [InlineData(RevoluteDefect.NegativeFrictionTorque)]
    [InlineData(RevoluteDefect.NaNFrictionTorque)]
    [InlineData(RevoluteDefect.InfiniteFrictionTorque)]
    [InlineData(RevoluteDefect.NegativeInfiniteFrictionTorque)]
    public async Task MalformedRevoluteRowsRefuseAtCommandAndResponseBoundariesAndLeaveTheInstalledWorldUnchanged(RevoluteDefect defect)
    {
        await using var world = await WorkshopIntegrationHarness.Building(LeverConstruction);
        var before = world.Committed;
        var original = world.Simulation.Scene;
        var request = WorkshopWireFlatBuffers.EncodeCommand(world.Command(WorkshopCommandKind.Construct, LeverConstruction with { Revision = new(3) }));
        var response = WorkshopWireFlatBuffers.EncodeResponse(world.Latest with { Scene = original });
        Assert.Single(WorkshopWireFlatBuffers.DecodeCommand(request).Scene!.Physics.Revolutes.ToArray());
        Assert.Single(WorkshopWireFlatBuffers.DecodeResponse(response).Scene!.Physics.Revolutes.ToArray());
        Poison(request, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        Poison(response, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"));

        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => world.Router.Dispatch(request)).Reason);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(response)).Reason);
        Assert.Same(original, world.Simulation.Scene);
        Assert.Equal(before, world.Committed);

        void Poison(byte[] bytes, int sceneField)
        {
            var buffer = new ByteBuffer(bytes);
            var row = Assert.Single(Rows(Child(new Table(4 + buffer.GetInt(4), buffer), sceneField), WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolutes")));
            switch (defect)
            {
                case RevoluteDefect.LimitOrder: // lower := upper
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("lower"))), BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("upper")))));
                    break;
                case RevoluteDefect.UnadmittedBody: // body_b names no scene body
                    BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("body_b"))), ulong.MaxValue);
                    break;
                case RevoluteDefect.NegativeFrictionTorque: // friction_torque := -1 (the lever writes 2, so the slot is present)
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("friction_torque"))), -1f);
                    break;
                case RevoluteDefect.NaNFrictionTorque:
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("friction_torque"))), float.NaN);
                    break;
                case RevoluteDefect.InfiniteFrictionTorque:
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("friction_torque"))), float.PositiveInfinity);
                    break;
                case RevoluteDefect.NegativeInfiniteFrictionTorque:
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("friction_torque"))), float.NegativeInfinity);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(defect));
            }
        }
    }

    /// <summary>engine-revolute-drive: the compiled lever with its hinge made Continuous (full-turn limits), a supplied drive on it and a
    /// consumer node on the lever naming that drive with its typed kind: a negative target and torque no shipped package declares (the
    /// Motor's compiled drive is covered by MotorTests).</summary>
    private static WorkshopCompiledScene DrivenLeverScene()
    {
        var compiled = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, LeverConstruction, new(101, 206), new(7));
        var physics = compiled.Physics;
        var hinge = Assert.Single(physics.Revolutes.ToArray()) with
        {
            Lower = -MathF.PI, Upper = MathF.PI, Travel = CuriousContraptions.Abstractions.Mechanical.RevoluteTravel.Continuous
        };
        SupplyNodeDeclaration consumer = new(new(physics.NextIdentity), hinge.BodyA, SupplyNodeKind.Consumer, Consumers: [SupplyConsumer.Revolute(hinge.Id)]);
        return new WorkshopCompiledScene(compiled.Identity, compiled.Revision, compiled.Settings,
            new PhysicsSceneDeclaration(physics.Document, physics.NextIdentity + 1, physics.Bodies, physics.Colliders, physics.Materials,
                physics.Sensors, physics.Guides, physics.Triggers, physics.ContactWorks, physics.OrientationSensors,
                physics.Electrical.Sources.ToArray(), physics.Electrical.Bindings.ToArray(), physics.Prismatics,
                [.. physics.SupplyGraph.Nodes.ToArray(), consumer], physics.SupplyGraph.Edges.ToArray(), physics.ContactLoadSensors,
                physics.PrismaticDrives, physics.TensileSpans, revolutes: [hinge], revoluteDrives: [new(hinge.Id, -7.5f, 3.25f, 7.5f)]),
            compiled.Activation, compiled.Presentation, compiled.Owners, compiled.RunControls);
    }

    // engine-revolute-drive: the hinge's travel, its drive (a negative target and a torque no other field carries) and the typed consumer
    // that names it decode unchanged from the command wire.
    [Fact]
    public void ADrivenContinuousHingeAndItsTypedConsumerCrossTheCommandWire()
    {
        var scene = DrivenLeverScene();

        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(Construct(scene))).Scene!.Physics;

        Assert.Equal(scene.Physics.Revolutes.ToArray(), decoded.Revolutes.ToArray());
        Assert.Equal(scene.Physics.RevoluteDrives.ToArray(), decoded.RevoluteDrives.ToArray());
        Assert.Equal(scene.Physics.SupplyGraph.Nodes.ToArray().Select(node => node.Consumers.IsDefault ? [] : node.Consumers.ToArray()),
            decoded.SupplyGraph.Nodes.ToArray().Select(node => node.Consumers.ToArray()));
    }

    public enum DriveDefect
    {
        UndefinedTravel, ContinuousNarrowLower, ContinuousWithSpring, NaNTargetSpeed, OverspeedTarget, ZeroTorque, UndefinedConsumerKind, MaxSpeedBelowTarget
    }

    /// <summary>A Construct command carrying <paramref name="scene"/>, encoded with every scalar written even at its default, so a zero
    /// field (such as the continuous hinge's stiffness) has a slot to poison.</summary>
    private static byte[] CommandWithEveryField(ICompiledScene scene)
    {
        var builder = new FlatBufferBuilder(1024) { ForceDefaults = true };
        var installation = WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength];
        new RuntimeSessionId(101, 206).WriteTo(sessionBytes);
        var session = CuriousContraptions.Wire.WorkshopCommand.CreateSessionVector(builder, sessionBytes);
        CuriousContraptions.Wire.WorkshopCommand.StartWorkshopCommand(builder);
        CuriousContraptions.Wire.WorkshopCommand.AddSequence(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddKind(builder, CuriousContraptions.Wire.CommandKind.Construct);
        CuriousContraptions.Wire.WorkshopCommand.AddEpoch(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddRevision(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddRevisionKind(builder, (uint)ExpectedRevisionKind.Exact);
        CuriousContraptions.Wire.WorkshopCommand.AddSession(builder, session);
        CuriousContraptions.Wire.WorkshopCommand.AddCadence(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddProjection(builder, 1);
        CuriousContraptions.Wire.WorkshopCommand.AddScene(builder, installation);
        builder.FinishSizePrefixed(CuriousContraptions.Wire.WorkshopCommand.EndWorkshopCommand(builder).Value,
            WorkshopWireFlatBuffers.FileIdentifier(CuriousContraptions.Wire.WireRootIdentifier.WorkshopCommand));
        return builder.SizedByteArray();
    }

    // engine-revolute-drive: a revolute row with an undefined travel, a continuous row whose lower limit is not −π or that carries a
    // spring, a drive row whose target speed is NaN or beyond the 128 rad/s envelope or whose torque is zero, and a consumer naming an
    // undefined drive kind are each refused at the command decode boundary.
    [Theory]
    [InlineData(DriveDefect.UndefinedTravel)]
    [InlineData(DriveDefect.ContinuousNarrowLower)]
    [InlineData(DriveDefect.ContinuousWithSpring)]
    [InlineData(DriveDefect.NaNTargetSpeed)]
    [InlineData(DriveDefect.OverspeedTarget)]
    [InlineData(DriveDefect.ZeroTorque)]
    [InlineData(DriveDefect.UndefinedConsumerKind)]
    [InlineData(DriveDefect.MaxSpeedBelowTarget)]
    public void MalformedDriveRowsRefuseAtTheCommandBoundary(DriveDefect defect)
    {
        var request = CommandWithEveryField(DrivenLeverScene());
        Assert.Single(WorkshopWireFlatBuffers.DecodeCommand(request).Scene!.Physics.RevoluteDrives.ToArray());
        var buffer = new ByteBuffer(request);
        var scene = Child(new Table(4 + buffer.GetInt(4), buffer), WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene")); // WorkshopCommand.scene
        switch (defect)
        {
            case DriveDefect.UndefinedTravel: // CompiledSceneRecord.revolutes[0].travel := 2
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolutes"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("travel"))), 2);
                break;
            case DriveDefect.ContinuousNarrowLower: // revolutes[0].lower := −3 (a continuous hinge's limits are exactly [−π, π])
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolutes"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("lower"))), -3f);
                break;
            case DriveDefect.ContinuousWithSpring: // revolutes[0].stiffness := 10
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolutes"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteConstraintDeclarationRecord>("stiffness"))), 10f);
                break;
            case DriveDefect.NaNTargetSpeed: // CompiledSceneRecord.revolute_drives[0].target_speed := NaN
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolute_drives"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteDriveDeclarationRecord>("target_speed"))), float.NaN);
                break;
            case DriveDefect.OverspeedTarget:
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolute_drives"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteDriveDeclarationRecord>("target_speed"))), MathF.BitIncrement(128f));
                break;
            case DriveDefect.ZeroTorque: // revolute_drives[0].max_torque := 0
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolute_drives"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteDriveDeclarationRecord>("max_torque"))), 0f);
                break;
            case DriveDefect.MaxSpeedBelowTarget: // revolute_drives[0].max_speed := one f32 step below its |target| (ENGINE-ROW-KERNEL)
                BinaryPrimitives.WriteSingleLittleEndian(request.AsSpan(Slot(Assert.Single(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("revolute_drives"))), WireSchemaLayout.VtableOffset<Wire.CapabilityRevoluteDriveDeclarationRecord>("max_speed"))), MathF.BitDecrement(7.5f));
                break;
            case DriveDefect.UndefinedConsumerKind: // supply_nodes[last].consumers[0].kind := 2
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(Slot(Assert.Single(Rows(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("supply_nodes"))[^1],
                    WireSchemaLayout.VtableOffset<Wire.CapabilitySupplyNodeDeclarationRecord>("consumers"))), WireSchemaLayout.VtableOffset<Wire.CapabilitySupplyConsumerRecord>("kind"))), 2);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }

        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(request)).Reason);
    }

    private static WorkshopConstruction TrampolineConstruction => new(new(2), WorkshopCadenceSettings.Default(), new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("trampoline"), new(1), 0, 3, 0, 0, 0, 0, 1)));

    public enum SurfaceBindingSource { ExactFrame, Absent, DifferentFrame }

    [Theory]
    [InlineData(SurfaceBindingSource.ExactFrame)]
    [InlineData(SurfaceBindingSource.Absent)]
    [InlineData(SurfaceBindingSource.DifferentFrame)]
    public async Task SurfaceDeflectionBindingsRequireTheExactFrameAtCompiledAndWireBoundaries(SurfaceBindingSource source)
    {
        await using var world = await WorkshopIntegrationHarness.Building(TrampolineConstruction);
        var installed = world.Simulation.Scene;
        var before = world.Simulation.Committed;
        var command = world.Command(WorkshopCommandKind.Construct, TrampolineConstruction with { Revision = new(3) });
        var compiled = command.Scene!;
        Assert.NotEqual(installed.Revision, compiled.Revision);
        var owner = TrampolineConstruction.Instances[0].Id;
        var track = Assert.Single(compiled.Presentation, row => row.Declaration.Driver == PresentationDriver.CommittedSurfaceDeflection);
        var surface = Assert.Single(compiled.Physics.CompliantSurfaces.ToArray());
        Assert.Equal(owner, track.Owner);
        Assert.Equal(owner, surface.Body);

        // Both static frames belong to the same root, so package ownership alone cannot admit the binding.
        var physics = compiled.Physics;
        var root = Assert.Single(physics.Bodies.ToArray(), body => body.Id == owner);
        var sibling = root with { Id = new(physics.NextIdentity) };
        PhysicsSceneDeclaration PhysicsWith(params CompliantSurfaceDeclaration[] surfaces) =>
            new(physics.Document, physics.NextIdentity + 1, [.. physics.Bodies, sibling], physics.Colliders,
                physics.Materials, physics.Sensors, physics.Guides, compliantSurfaces: surfaces);
        WorkshopCompiledScene WithPhysics(PhysicsSceneDeclaration declaration, bool bindSurface = true) =>
            new(compiled.Identity, compiled.Revision, compiled.Settings, declaration, compiled.Activation,
                bindSurface ? compiled.Presentation : compiled.Presentation.Where(row => row.Target != track.Target),
                compiled.Owners, compiled.RunControls, compiled.MechanicalLinks);

        var valid = WithPhysics(PhysicsWith(surface));
        var request = WorkshopWireFlatBuffers.EncodeCommand(command with { Scene = valid });
        var response = WorkshopWireFlatBuffers.EncodeResponse(world.Latest with { Scene = valid });
        AssertExactSurfaceBinding(owner, WorkshopWireFlatBuffers.DecodeCommand(request).Scene!);
        AssertExactSurfaceBinding(owner, WorkshopWireFlatBuffers.DecodeResponse(response).Scene!);
        if (source == SurfaceBindingSource.ExactFrame) return;

        var invalid = source == SurfaceBindingSource.Absent ? PhysicsWith() : PhysicsWith(surface with { Body = sibling.Id });
        Assert.Throws<ArgumentException>(() => WithPhysics(invalid));
        // Keep the read coherent with the altered declaration so decode must reject the dangling binding.
        CompliantSurfaceRead[] accompanying = source == SurfaceBindingSource.Absent ? [] : [new(sibling.Id, 0f)];
        var unbound = WithSurfaceObservations(world.Latest with { Scene = WithPhysics(invalid, bindSurface: false) }, accompanying);
        var decodedUnbound = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(unbound));
        Assert.Equal(accompanying, decodedUnbound.Read.Presentation.Surfaces.ToArray());
        ChangeSurfaceSource(request, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"), source, sibling.Id);
        ChangeSurfaceSource(response, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"), source, sibling.Id);
        var responseBuffer = new ByteBuffer(response);
        var responseRoot = new Table(4 + responseBuffer.GetInt(4), responseBuffer);
        ChangeSurfaceRow(response, responseRoot, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("compliant_surfaces"),
            WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceReadRecord>("frame"), source, sibling.Id);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => world.Router.Dispatch(request)).Reason);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(response)).Reason);

        var after = world.Simulation.Committed;
        Assert.Same(installed, world.Simulation.Scene);
        Assert.Equal((before.Epoch, before.Revision, before.PhysicalRevision), (after.Epoch, after.Revision, after.PhysicalRevision));
        NoFixedCapacityTests.AssertSameState(before, after, "refused surface binding");
        // An unloaded surface has exactly zero deflection in the unchanged committed state.
        var unloaded = new CompliantSurfaceRead(owner, 0f);
        Assert.Equal(unloaded, Assert.Single(before.Presentation.Surfaces.ToArray()));
        Assert.Equal(unloaded, Assert.Single(after.Presentation.Surfaces.ToArray()));

        var run = world.Command(WorkshopCommandKind.Run);
        Assert.Equal(command.Sequence, run.Sequence);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await world.Dispatch(run)).Result.Outcome);
        var next = Assert.Single(await world.Advance(1));
        Assert.True(next.Tick.Value > before.Tick.Value, "The installed simulation still publishes a new committed read.");
        Assert.Equal(unloaded, Assert.Single(next.Presentation.Surfaces.ToArray()));
    }

    private static void AssertExactSurfaceBinding(GpuBodyId frame, ICompiledScene scene)
    {
        var track = Assert.Single(scene.Presentation, row => row.Declaration.Driver == PresentationDriver.CommittedSurfaceDeflection);
        Assert.Equal(frame, track.Owner);
        Assert.Equal(frame, Assert.Single(scene.Physics.CompliantSurfaces.ToArray()).Body);
    }

    private static void ChangeSurfaceSource(byte[] bytes, int sceneField, SurfaceBindingSource source, GpuBodyId sibling)
    {
        var buffer = new ByteBuffer(bytes);
        var scene = Child(new Table(4 + buffer.GetInt(4), buffer), sceneField);
        ChangeSurfaceRow(bytes, scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("compliant_surfaces"),
            WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceRecord>("body"), source, sibling);
    }

    private static void ChangeSurfaceRow(byte[] bytes, Table parent, int vectorField, int frameField,
        SurfaceBindingSource source, GpuBodyId sibling)
    {
        if (source == SurfaceBindingSource.Absent)
        {
            // The FlatBuffers vector length is the word immediately before its first element.
            var vector = parent.__vector(Slot(parent, vectorField) - parent.bb_pos);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(vector - sizeof(int)), 0);
            return;
        }
        var row = Assert.Single(Rows(parent, vectorField));
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(row, frameField)), sibling.Value);
    }

    public enum CommittedSurfaceDefect { Missing, WrongFrame, Surplus }

    [Theory]
    [InlineData(CommittedSurfaceDefect.Missing, true)]
    [InlineData(CommittedSurfaceDefect.WrongFrame, true)]
    [InlineData(CommittedSurfaceDefect.Missing, false)]
    [InlineData(CommittedSurfaceDefect.WrongFrame, false)]
    public async Task CommittedSurfaceReadsRequireExactDeclaredFramesAtResponseBoundary(CommittedSurfaceDefect defect, bool reverse)
    {
        var first = TrampolineConstruction.Instances[0];
        var second = WorkshopInput.Generic(RuntimeTestServices.Bundle, first.PartId, new(2), 4, 3, 0, 0, 0, 0, 1);
        var third = WorkshopInput.Generic(RuntimeTestServices.Bundle, first.PartId, new(3), -4, 3, 0, 0, 0, 0, 1);
        GpuBodyId foreignFrame = new(4);
        var construction = TrampolineConstruction with { Instances = new(first, second, third, WallWithoutSurface(foreignFrame)) };
        await using var world = await WorkshopIntegrationHarness.Building(construction);
        var compiled = world.Simulation.Scene;
        var source = compiled.Physics.CompliantSurfaces.ToArray();
        var ids = source.Select(surface => surface.Id).OrderBy(id => id.Value).ToArray();
        var beds = source.ToDictionary(surface => surface.Body);
        GpuBodyId[] declarationOrder = reverse ? [third.Id, second.Id, first.Id] : [second.Id, first.Id, third.Id];
        var scene = WithCompiledSurfaces(compiled,
            declarationOrder.Select((frame, index) => beds[frame] with { Id = ids[index] }).ToArray());

        var valid = world.Latest with { Scene = scene };
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(valid);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(bytes);
        Assert.NotEqual(default, decoded.Read.Epoch);
        Assert.Equal(default, decoded.Read.Tick);
        Assert.Equal(declarationOrder, decoded.Scene!.Physics.CompliantSurfaces.ToArray().Select(surface => surface.Body));
        // Every installed frame already has a row at tick zero, with exactly zero deflection before loading.
        CompliantSurfaceRead[] unloaded = [new(first.Id, 0f), new(second.Id, 0f), new(third.Id, 0f)];
        Assert.Equal(unloaded, decoded.Read.Presentation.Surfaces.ToArray());

        var buffer = new ByteBuffer(bytes);
        var root = new Table(4 + buffer.GetInt(4), buffer);
        var surfaces = WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("compliant_surfaces");
        var rows = Rows(root, surfaces);
        if (defect == CommittedSurfaceDefect.Missing)
        {
            var vector = root.__vector(Slot(root, surfaces) - root.bb_pos);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(vector - sizeof(int)), rows.Length - 1);
        }
        else
        {
            var frame = Slot(rows[^1], WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceReadRecord>("frame"));
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(frame), foreignFrame.Value);
        }
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(bytes)).Reason);
    }

    [Theory]
    [InlineData(CommittedSurfaceDefect.Missing)]
    [InlineData(CommittedSurfaceDefect.WrongFrame)]
    [InlineData(CommittedSurfaceDefect.Surplus)]
    public async Task MalformedCommittedSurfaceReadsLeaveInstalledPresentationUnchanged(CommittedSurfaceDefect defect)
    {
        var bed = TrampolineConstruction.Instances[0];
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0, 5, 0, 0, 0, 0, 1);
        GpuBodyId foreignFrame = new(3);
        var construction = TrampolineConstruction with { Instances = new(bed, ball, WallWithoutSurface(foreignFrame)) };
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var start = world.Latest;
        var evaluator = new WorkshopDeclaredPresentation(new AnimationServices(), world.Simulation.Scene, start);
        var steps = construction.Settings.PhysicalStepsPerCommit;
        var startTime = new PhysicalTime(start.Read.Tick.Value * steps);
        var rest = Assert.Single(evaluator.Advance(startTime), sample => sample.Owner == bed.Id);
        var stallGuard = start.Read.Tick.Value + 2UL * construction.Settings.SimulationRate.Numerator;
        DeclaredPresentationSample expected;
        PhysicalTime loadedTime;
        do
        {
            Assert.True(world.Committed.Tick.Value < stallGuard, "The dropped ball should lower the mapped bed within the observation window.");
            await world.Advance(1);
            loadedTime = new PhysicalTime(world.Committed.Tick.Value * steps);
            expected = Assert.Single(world.Presentation!.Advance(loadedTime), sample => sample.Owner == bed.Id);
        }
        while (BitConverter.UInt32BitsToSingle(expected.Value.CanonicalBits) >= BitConverter.UInt32BitsToSingle(rest.Value.CanonicalBits));
        var valid = world.Latest;
        var loaded = Assert.Single(valid.Read.Presentation.Surfaces.ToArray());
        Assert.True(valid.Publication.Value > start.Publication.Value);
        var invalid = defect switch
        {
            CommittedSurfaceDefect.Missing => WithSurfaceObservations(valid),
            CommittedSurfaceDefect.WrongFrame => WithSurfaceObservations(valid, loaded with { Frame = foreignFrame }),
            CommittedSurfaceDefect.Surplus => WithSurfaceObservations(valid, loaded, new(foreignFrame, 0f)),
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        Assert.Throws<ArgumentException>(() => evaluator.Accept(invalid));
        Assert.Equal(rest, Assert.Single(evaluator.Advance(loadedTime), sample => sample.Owner == bed.Id));

        evaluator.Accept(valid);
        Assert.Equal(expected, Assert.Single(evaluator.Advance(loadedTime), sample => sample.Owner == bed.Id));
    }

    [Fact]
    public async Task CommittedSurfaceDeflectionMustRespectStrokeAndAdmissionState()
    {
        var first = TrampolineConstruction.Instances[0];
        var second = WorkshopInput.Generic(RuntimeTestServices.Bundle, first.PartId, new(2), 4, 3, 0, 0, 0, 0, 1);
        var construction = TrampolineConstruction with { Instances = new(first, second) };
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var compiled = world.Simulation.Scene;
        var surfaces = compiled.Physics.CompliantSurfaces.ToArray();
        var wide = Assert.Single(surfaces, row => row.Body == first.Id);
        var narrow = Assert.Single(surfaces, row => row.Body == second.Id);
        var ids = surfaces.Select(row => row.Id).OrderBy(id => id.Value).ToArray();
        narrow = narrow with { Id = ids[0], MaxStroke = wide.MaxStroke - wide.ArrivalDepth };
        wide = wide with { Id = ids[1] };
        var scene = WithCompiledSurfaces(compiled, [wide, narrow]);
        Assert.Equal(new[] { narrow.Body, wide.Body }, scene.Physics.CompliantSurfaces.ToArray().Select(row => row.Body));
        var initial = world.Latest with { Scene = scene };
        var raisedAtAdmission = AssertSurfaceBoundary(initial, new(wide.Body, 0f), wide.ArrivalDepth);
        // Fresh admission encodes canonical positive zero for exactly this frame.
        var signedZeroAtAdmission = AssertSurfaceBoundary(initial, new(wide.Body, 0f), BitConverter.UInt32BitsToSingle(0x80000000u));
        Assert.True(initial.Read.PhysicalRevision.IsAdmission);
        Assert.Throws<ArgumentException>(() => new WorkshopDeclaredPresentation(new AnimationServices(), scene, raisedAtAdmission));
        Assert.Throws<ArgumentException>(() => new WorkshopDeclaredPresentation(new AnimationServices(), scene, signedZeroAtAdmission));
        var evaluator = new WorkshopDeclaredPresentation(new AnimationServices(), scene, initial);
        var rest = Assert.Single(evaluator.Advance(default(PhysicalTime)), sample => sample.Owner == wide.Body);

        await world.Advance(1);
        var atStroke = WithSurfaceObservations(world.Latest with { Scene = scene }, new(wide.Body, wide.MaxStroke), new(narrow.Body, 0f));
        Assert.False(atStroke.Read.PhysicalRevision.IsAdmission);
        var belowBack = AssertSurfaceBoundary(atStroke, new(wide.Body, wide.MaxStroke), MathF.BitIncrement(wide.MaxStroke));
        Assert.Throws<ArgumentException>(() => evaluator.Accept(belowBack));
        // The same exact depth belongs within the wide frame's stroke and outside the narrow frame's stroke.
        var tooDeepForNarrow = AssertSurfaceBoundary(atStroke, new(narrow.Body, 0f), wide.MaxStroke);
        Assert.Throws<ArgumentException>(() => evaluator.Accept(tooDeepForNarrow));
        evaluator.Accept(atStroke);
        var time = new PhysicalTime(atStroke.Read.Tick.Value * scene.Settings.PhysicalStepsPerCommit);
        var sample = Assert.Single(evaluator.Advance(time), value => value.Owner == wide.Body);
        Assert.True(BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits) < BitConverter.UInt32BitsToSingle(rest.Value.CanonicalBits));
    }

    private static WorkshopCompiledScene WithCompiledSurfaces(ICompiledScene compiled, CompliantSurfaceDeclaration[] surfaces)
    {
        var physics = compiled.Physics;
        var declaration = new PhysicsSceneDeclaration(physics.Document, physics.NextIdentity, physics.Bodies, physics.Colliders,
            physics.Materials, physics.Sensors, physics.Guides, compliantSurfaces: surfaces);
        return new(compiled.Identity, compiled.Revision, compiled.Settings, declaration, compiled.Activation,
            compiled.Presentation, compiled.Owners, compiled.RunControls, compiled.MechanicalLinks);
    }

    private static WorkshopResponse AssertSurfaceBoundary(WorkshopResponse valid, CompliantSurfaceRead expected, float invalidDeflection)
    {
        var observations = valid.Read.Presentation.Surfaces.ToArray();
        var index = Array.FindIndex(observations, row => row.Frame == expected.Frame);
        Assert.NotEqual(-1, index);
        observations[index] = expected with { Deflection = invalidDeflection };
        var invalid = WithSurfaceObservations(valid, observations);
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(invalid));

        var bytes = WorkshopWireFlatBuffers.EncodeResponse(valid, new FlatBufferBuilder(1024) { ForceDefaults = true });
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(bytes).Read.Presentation.Surfaces[index];
        Assert.Equal(expected.Frame, decoded.Frame);
        Assert.Equal(BitConverter.SingleToUInt32Bits(expected.Deflection), BitConverter.SingleToUInt32Bits(decoded.Deflection));
        var buffer = new ByteBuffer(bytes);
        var root = new Table(4 + buffer.GetInt(4), buffer);
        var row = Rows(root, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("compliant_surfaces"))[index];
        var slot = Slot(row, WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceReadRecord>("deflection"));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(slot), invalidDeflection);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(bytes)).Reason);
        return invalid;
    }

    [Fact]
    public void UninstalledResponseRefusesCompliantSurfaceObservations()
    {
        var empty = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Uninitialized,
            default, new(101, 206));
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(empty));
        Assert.Equal(empty.Sequence, decoded.Sequence);
        Assert.Equal(empty.Session, decoded.Session);
        Assert.Equal(default, decoded.Read.Epoch);
        Assert.Null(decoded.Read.Capture);
        Assert.Null(decoded.Scene);
        Assert.Empty(decoded.Read.Presentation.Surfaces.ToArray());

        // Use the current generated writers to present the observation to the real decoder.
        var observation = new CompliantSurfaceRead(new(1), .1f);
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(WithSurfaceObservations(empty, observation)));
        var builder = new FlatBufferBuilder(128);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength];
        empty.Session.WriteTo(sessionBytes);
        var session = Wire.WorkshopResponse.CreateSessionVector(builder, sessionBytes);
        var row = Wire.CompliantSurfaceReadRecord.CreateCompliantSurfaceReadRecord(builder, observation.Frame.Value, observation.Deflection);
        var surfaces = Wire.WorkshopResponse.CreateCompliantSurfacesVector(builder, [row]);
        Wire.WorkshopResponse.StartWorkshopResponse(builder);
        Wire.WorkshopResponse.AddSequence(builder, empty.Sequence.Value);
        Wire.WorkshopResponse.AddSession(builder, session);
        Wire.WorkshopResponse.AddCompliantSurfaces(builder, surfaces);
        Wire.WorkshopResponse.AddPhysicalCommit(builder, Wire.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, empty.Read.PhysicalRevision.Value));
        builder.FinishSizePrefixed(Wire.WorkshopResponse.EndWorkshopResponse(builder).Value,
            WorkshopWireFlatBuffers.FileIdentifier(Wire.WireRootIdentifier.WorkshopResponse));
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(builder.SizedByteArray())).Reason);
    }

    private static WorkshopGenericInstance WallWithoutSurface(GpuBodyId frame) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), frame, 8, 3, 0, 0, 0, 0, 1);

    private static WorkshopResponse WithSurfaceObservations(WorkshopResponse response, params CompliantSurfaceRead[] surfaces)
    {
        var current = response.Read.Presentation;
        var presentation = new PhysicsPresentationRead(current.Actuators, current.Loads, current.Logic,
            current.Ropes, current.Guides, surfaces, current.Transmissions, current.Retentions);
        return response with { Read = response.Read with { Presentation = presentation } };
    }

    public enum CompliantSurfaceDefect { CollapsedFootprint, UnadmittedBody, ZeroArrivalDepth }

    // Story 10.5: a compliant-surface row whose footprint half extent is zero, whose frame body is not in the scene, or whose arrival
    // depth is zero is refused at both decode boundaries that carry a compiled scene, and the refused command leaves the installed
    // Trampoline world unchanged.
    [Theory]
    [InlineData(CompliantSurfaceDefect.CollapsedFootprint)]
    [InlineData(CompliantSurfaceDefect.UnadmittedBody)]
    [InlineData(CompliantSurfaceDefect.ZeroArrivalDepth)]
    public async Task MalformedCompliantSurfaceRowsRefuseAtCommandAndResponseBoundariesAndLeaveTheInstalledWorldUnchanged(CompliantSurfaceDefect defect)
    {
        await using var world = await WorkshopIntegrationHarness.Building(TrampolineConstruction);
        var before = world.Committed;
        var original = world.Simulation.Scene;
        var request = WorkshopWireFlatBuffers.EncodeCommand(world.Command(WorkshopCommandKind.Construct, TrampolineConstruction with { Revision = new(3) }));
        var response = WorkshopWireFlatBuffers.EncodeResponse(world.Latest with { Scene = original });
        Assert.Single(WorkshopWireFlatBuffers.DecodeCommand(request).Scene!.Physics.CompliantSurfaces.ToArray());
        Assert.Single(WorkshopWireFlatBuffers.DecodeResponse(response).Scene!.Physics.CompliantSurfaces.ToArray());
        Poison(request, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"));
        Poison(response, WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"));

        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => world.Router.Dispatch(request)).Reason);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(response)).Reason);
        Assert.Same(original, world.Simulation.Scene);
        Assert.Equal(before, world.Committed);

        void Poison(byte[] bytes, int sceneField)
        {
            var buffer = new ByteBuffer(bytes);
            var row = Assert.Single(Rows(Child(new Table(4 + buffer.GetInt(4), buffer), sceneField), WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("compliant_surfaces")));
            switch (defect)
            {
                case CompliantSurfaceDefect.CollapsedFootprint: // half_x := 0
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceRecord>("half_x"))), 0f);
                    break;
                case CompliantSurfaceDefect.UnadmittedBody: // body names no scene body
                    BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceRecord>("body"))), ulong.MaxValue);
                    break;
                case CompliantSurfaceDefect.ZeroArrivalDepth: // arrival_depth := 0
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(row, WireSchemaLayout.VtableOffset<Wire.CompliantSurfaceRecord>("arrival_depth"))), 0f);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(defect));
            }
        }
    }

    private static void Mutate(byte[] bytes, Defect defect)
    {
        var buffer = new ByteBuffer(bytes);
        var root = new Table(4 + buffer.GetInt(4), buffer);
        var scene = Child(root, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene")); // WorkshopCommand.scene
        var bodies = Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("bodies"));
        var body = bodies.Single(row => ReadUInt(row, WireSchemaLayout.VtableOffset<Wire.CapabilityRigidBodyDeclarationRecord>("motion")) == (uint)RigidMotionKind.Dynamic);
        var decoded = new CuriousContraptions.Wire.CapabilityRigidBodyDeclarationRecord().__assign(body.bb_pos, buffer);
        switch (defect)
        {
            case Defect.UnknownMotion:
                WriteUInt(body, WireSchemaLayout.VtableOffset<Wire.CapabilityRigidBodyDeclarationRecord>("motion"), uint.MaxValue);
                Assert.Equal(uint.MaxValue, decoded.Motion); break;
            case Defect.NarrowedMotion:
                WriteUInt(body, WireSchemaLayout.VtableOffset<Wire.CapabilityRigidBodyDeclarationRecord>("motion"), 256);
                Assert.Equal(256U, decoded.Motion); break;
            case Defect.NonfiniteMass:
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Slot(body, WireSchemaLayout.VtableOffset<Wire.CapabilityRigidBodyDeclarationRecord>("mass"))), float.NaN);
                Assert.True(float.IsNaN(decoded.Mass)); break;
            case Defect.ForeignColliderBody:
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("colliders"))[0], WireSchemaLayout.VtableOffset<Wire.CapabilityColliderDeclarationRecord>("body"))), ulong.MaxValue); break;
            case Defect.ForeignTrigger:
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(Slot(Rows(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("activation_nodes"))[0], WireSchemaLayout.VtableOffset<Wire.CapabilityActivationNodeDeclarationRecord>("trigger"))), ulong.MaxValue); break;
            case Defect.WrongSubsteps: WriteUInt(scene, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("activation_substeps"), 2); break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        void WriteUInt(Table table, int fieldOffset, uint value) =>
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(Slot(table, fieldOffset)), value);
    }

    // Rebuild one malformed inline fixture row with the generated struct writer.
    internal static void ReplaceStruct(Span<byte> destination, Action<FlatBufferBuilder> write)
    {
        var builder = new FlatBufferBuilder(128);
        write(builder);
        var bytes = builder.DataBuffer.ToArray(builder.DataBuffer.Length - builder.Offset, builder.Offset);
        bytes.CopyTo(destination);
    }

    private static uint ReadUInt(Table table, int fieldOffset)
    {
        var offset = table.__offset(fieldOffset);
        return offset == 0 ? 0 : table.bb.GetUint(table.bb_pos + offset);
    }
    internal static int Slot(Table table, int fieldOffset)
    {
        var offset = table.__offset(fieldOffset);
        Assert.NotEqual(0, offset); return table.bb_pos + offset;
    }
    internal static Table Child(Table table, int fieldOffset) => new(table.__indirect(Slot(table, fieldOffset)), table.bb);
    internal static Table[] Rows(Table table, int fieldOffset)
    {
        var offset = table.__offset(fieldOffset);
        Assert.NotEqual(0, offset);
        var start = table.__vector(offset);
        return Enumerable.Range(0, table.__vector_len(offset))
            .Select(index => new Table(table.__indirect(start + 4 * index), table.bb)).ToArray();
    }
}
