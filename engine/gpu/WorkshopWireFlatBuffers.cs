using CuriousContraptions.Abstractions;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Google.FlatBuffers;
using CuriousContraptions.Wire;

namespace CuriousContraptions.Gpu;

/// <summary>The runtime Workshop codec: commands, responses, compiled installations and diagnostics are FlatBuffers of
/// <c>schemas/workshop_wire.fbs</c>. Authoring and saves belong to the main-only authoring codec. Every buffer is size-prefixed and carries
/// its root's identifier; each is decoded once, and a buffer that is not exactly one verified root of the expected kind is a
/// <see cref="WireFaultException"/> naming why. Nothing else decodes these messages.</summary>
public static partial class WorkshopWireFlatBuffers
{
    private const int IdentifierOffset = FlatBufferConstants.SizePrefixLength + sizeof(int);
    private const int FrameHeaderBytes = IdentifierOffset + FlatBufferConstants.FileIdentifierLength;

    /// <summary>The one conversion of a root identifier: the schema's <see cref="WireRootIdentifier"/> value is the identifier's
    /// four bytes read as a little-endian uint32, so its four bytes in that order are the identifier the FlatBuffers runtime
    /// writes and verifies. Total over uint32: a value that names no member converts too.</summary>
    internal static string FileIdentifier(WireRootIdentifier root)
    {
        Span<byte> bytes = stackalloc byte[FlatBufferConstants.FileIdentifierLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)root);
        return System.Text.Encoding.Latin1.GetString(bytes);
    }

    /// <summary>The one decode boundary: the size prefix must cover the buffer exactly, the root identifier must be the expected one
    /// and the FlatBuffers verifier, which refuses a field the schema does not define in any table, must admit the root. Returns
    /// the buffer positioned at its root.</summary>
    internal static ByteBuffer OpenFrame(ReadOnlySpan<byte> bytes, WireRootIdentifier root, VerifyTableAction verify)
    {
        var identifier = FileIdentifier(root);
        if (bytes.Length < FlatBufferConstants.SizePrefixLength)
            throw new WireFaultException(WireFaultReason.Truncated, $"A {identifier} buffer is shorter than its size prefix.");
        var declared = (long)BinaryPrimitives.ReadUInt32LittleEndian(bytes) + FlatBufferConstants.SizePrefixLength;
        if (declared > bytes.Length)
            throw new WireFaultException(WireFaultReason.Truncated, $"A {identifier} buffer holds {bytes.Length} of its {declared} bytes.");
        if (declared < bytes.Length)
            throw new WireFaultException(WireFaultReason.TrailingBytes, $"A {identifier} buffer has {bytes.Length - declared} bytes after its {declared}.");
        if (bytes.Length < FrameHeaderBytes || !IsIdentifier(bytes[IdentifierOffset..FrameHeaderBytes], identifier))
            throw new WireFaultException(WireFaultReason.UnknownIdentifier, $"The buffer is not a {identifier} root.");
        var buffer = new ByteBuffer(bytes.ToArray());
        bool verified;
        // The vendored verifier's own offset arithmetic (Convert.ToUInt32 of a hostile signed offset) overflows on some corrupt
        // buffers instead of answering false: that is its refusal too, and only here.
        try { verified = new Verifier(buffer).SetMaxTables(TableVisitBudget(bytes.Length)).VerifyBuffer(identifier, true, verify); }
        catch (OverflowException failure)
        { throw new WireFaultException(WireFaultReason.VerifierRejected, $"The FlatBuffers verifier refused a {identifier} buffer.", failure); }
        if (!verified)
            throw new WireFaultException(WireFaultReason.VerifierRejected, $"The FlatBuffers verifier refused a {identifier} buffer.");
        return ByteBufferUtil.RemoveSizePrefix(buffer);
    }

    // Runtime roots contain compiled capability rows and nested presentation descriptors; authoring roots
    // contain instance/parameter vectors. No current path nests more than two table vectors.
    // Shared vectors are visited repeatedly: bounding unique tables by bytes would be incorrect.
    // Each offset vector has at most w four-byte entries, so 3+w+w*w bounds visits.
    // Leave one representable rejecting visit for the vendored increment-before-check counter.
    private static int TableVisitBudget(int bytes)
    {
        var words = (long)bytes / sizeof(int);
        return (int)Math.Min(int.MaxValue - 1L, checked(3L + words + words * words));
    }

    private static bool IsIdentifier(ReadOnlySpan<byte> bytes, string identifier)
    {
        for (var i = 0; i < FlatBufferConstants.FileIdentifierLength; i++)
            if (bytes[i] != identifier[i]) return false;
        return true;
    }

    private static RuntimeSessionId RequiredSession(byte[]? bytes) => bytes is { Length: RuntimeSessionId.ByteLength }
        ? RuntimeSessionCodec.Read(bytes)
        : throw new WireFaultException(WireFaultReason.MissingField, "A Workshop message requires its 16-byte runtime session.");

    private static byte[] RuntimeSessionBytes(RuntimeSessionId session)
    {
        var bytes = new byte[RuntimeSessionId.ByteLength]; session.WriteTo(bytes); return bytes;
    }

    private static VectorOffset Session(FlatBufferBuilder builder, RuntimeSessionId session)
    {
        var bytes = new byte[RuntimeSessionId.ByteLength];
        session.WriteTo(bytes);
        return Wire.WorkshopResponse.CreateSessionVectorBlock(builder, bytes);
    }

    public static byte[] EncodeCommand(WorkshopCommand command)
    {
        ValidateCommandEncoding(command);

        var builder = new FlatBufferBuilder(512);
        var session = Session(builder, command.Session);
        Offset<CompiledSceneRecord>? scene = command.Scene is { } built ? EncodeCompiledScene(builder, built) : null;

        Wire.WorkshopCommand.StartWorkshopCommand(builder);
        Wire.WorkshopCommand.AddSequence(builder, command.Sequence.Value);
        Wire.WorkshopCommand.AddKind(builder, (CommandKind)command.Kind);
        Wire.WorkshopCommand.AddEpoch(builder, command.Epoch.Value);
        Wire.WorkshopCommand.AddRevision(builder, command.Revision.Value);
        Wire.WorkshopCommand.AddRevisionKind(builder, (uint)command.RevisionKind);
        Wire.WorkshopCommand.AddSession(builder, session);
        Wire.WorkshopCommand.AddCadence(builder, command.Cadence.Value);
        Wire.WorkshopCommand.AddProjection(builder, command.Projection.Value);
        if (command.Cut is { } cut) Wire.WorkshopCommand.AddCutSpan(builder, cut.Value);
        if (command.RunControl is { } control)
            Wire.WorkshopCommand.AddRunControl(builder, RunControlCommandRecord.CreateRunControlCommandRecord(builder, control.Owner.Value,
                control.Control.Value, control.Value.Scalar, (byte)control.Value.Kind, (Wire.ElectricalEnable)control.Value.Enable));
        if (command.Target is { } identity)
            Wire.WorkshopCommand.AddTarget(builder, CommandIdentityRecord.CreateCommandIdentityRecord(builder,
                identity.Sequence.Value, identity.Epoch.Value, identity.Revision.Value, identity.Cadence.Value, identity.Projection.Value));
        if (scene is { } record) Wire.WorkshopCommand.AddScene(builder, record);
        builder.FinishSizePrefixed(Wire.WorkshopCommand.EndWorkshopCommand(builder).Value, FileIdentifier(WireRootIdentifier.WorkshopCommand));
        return builder.SizedByteArray();
    }

    public static WorkshopCommand DecodeCommand(ReadOnlySpan<byte> bytes)
    {
        var fb = Wire.WorkshopCommand.GetRootAsWorkshopCommand(OpenFrame(bytes, WireRootIdentifier.WorkshopCommand, WorkshopCommandVerify.Verify));
        var session = RequiredSession(fb.GetSessionArray());

        var revisionKind = (ExpectedRevisionKind)fb.RevisionKind;
        if (!ClosedSet.IsDefined(revisionKind) ||
            (revisionKind == ExpectedRevisionKind.Any && fb.Revision != 0))
            throw new ArgumentException("Unsupported expected revision.");

        var kind = (WorkshopCommandKind)fb.Kind;
        if (!ClosedSet.IsDefined(kind))
            throw new WireFaultException(WireFaultReason.UnknownCommand, $"The command names kind {(uint)fb.Kind}, which this game does not have.");
        var sequence = new CommandSequence(fb.Sequence);
        var cadence = new CadenceRevision(fb.Cadence);
        var projection = new ProjectionEpoch(fb.Projection);
        var hasScene = kind is WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence;
        if ((kind == WorkshopCommandKind.Initialize ? cadence.Value != 0 || projection.Value != 0 : cadence.Value == 0 || projection.Value == 0) ||
            sequence.Value == 0 ||
            (kind is WorkshopCommandKind.Construct or WorkshopCommandKind.Save && revisionKind != ExpectedRevisionKind.Exact) ||
            hasScene != fb.Scene.HasValue ||
            (kind == WorkshopCommandKind.ConfigureRunControl) != fb.RunControl.HasValue ||
            (kind == WorkshopCommandKind.CutRope) != fb.CutSpan.HasValue || fb.CutSpan == 0 ||
            (kind == WorkshopCommandKind.Cancel) != fb.Target.HasValue)
            throw new ArgumentException("Unsupported Workshop command shape.");

        WorkshopCommandIdentity? target = null;
        if (fb.Target is { } t)
        {
            target = new WorkshopCommandIdentity(new(t.Sequence), new(t.Epoch), new(t.Revision), new(t.Cadence), new(t.Projection));
            if (target.Value.Sequence.Value == 0 || target.Value.Epoch.Value == 0 || target.Value.Cadence.Value == 0 || target.Value.Projection.Value == 0)
                throw new ArgumentException("Cancel target must have a complete original identity.");
        }

        var runControl = DecodeRunControl(fb);

        var scene = fb.Scene is { } record ? DecodeCompiledScene(record) : null;
        return new WorkshopCommand(sequence, kind, new(fb.Epoch), new(fb.Revision), scene,
            target, revisionKind, session, cadence, projection, runControl, fb.CutSpan is { } cut ? new RopeSpanId(cut) : null);
    }

    public static byte[] EncodeResponse(WorkshopResponse response) => EncodeResponse(response, new FlatBufferBuilder(4096));

    private delegate VectorOffset EncodeResponseFamily(FlatBufferBuilder builder, in WorkshopRead read);
    private delegate void AddResponseFamily(FlatBufferBuilder builder, VectorOffset offset);
    private delegate void DecodeResponseFamily(Wire.WorkshopResponse record, ref ResponseReadState state);

    private enum ResponseReadPhase { Raw, Retention, Late }

    private readonly record struct ResponseFamily(
        EncodeResponseFamily Encode, AddResponseFamily Add, DecodeResponseFamily Decode,
        ResponseReadPhase Phase = ResponseReadPhase.Raw);

    // Row order preserves family decode faults. Phase boundaries preserve the intervening wrapper validations.
    private static readonly ImmutableArray<ResponseFamily> ResponseFamilies =
    [
        new(EncodeBodiesOffset,
            Wire.WorkshopResponse.AddBodies, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Bodies = DecodeBodiesRead(fb, state.Epoch, state.Tick)),
        new(EncodeCapturesOffset,
            Wire.WorkshopResponse.AddCaptures, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Captures = DecodeCapturesRead(fb)),
        new(EncodeActivationsOffset,
            Wire.WorkshopResponse.AddActivations, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Activations = DecodeActivationsRead(fb)),
        new(EncodeTimersOffset,
            Wire.WorkshopResponse.AddTimers, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Timers = DecodeTimersRead(fb)),
        new(EncodeEnergyStoreRead,
            Wire.WorkshopResponse.AddEnergyStores, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.EnergyStores = DecodeEnergyStoresRead(fb)),
        new(EncodeContactWorksOffset,
            Wire.WorkshopResponse.AddContactWorks, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.ContactWorks = DecodeContactWorksRead(fb)),
        new(EncodeElectricalOffset,
            Wire.WorkshopResponse.AddElectrical, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Electrical = DecodeElectricalRead(fb)),
        new(EncodeDriveTargetOffset,
            Wire.WorkshopResponse.AddDriveTargets, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.DriveTargets = DecodeDriveTargetsRead(fb)),
        new(EncodeRopesOffset,
            Wire.WorkshopResponse.AddRopes, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Ropes = DecodeRopesRead(fb)),
        new(EncodeGuideOffset,
            Wire.WorkshopResponse.AddRopeGuides, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Guides = DecodeGuidesRead(fb)),
        new(EncodeSurfaceOffset,
            Wire.WorkshopResponse.AddCompliantSurfaces, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Surfaces = DecodeSurfacesRead(fb)),
        new(EncodeTransmissionOffset,
            Wire.WorkshopResponse.AddTransmissions, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Transmissions = DecodeTransmissionsRead(fb)),
        new(EncodeLogicOffset,
            Wire.WorkshopResponse.AddElectricalLogic, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Logic = DecodeLogicRead(fb)),
        new(EncodeActuatorOffset,
            Wire.WorkshopResponse.AddActuatorDrives, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Actuators = DecodeActuatorsRead(fb)),
        new(EncodeLoadOffset,
            Wire.WorkshopResponse.AddContactLoads, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Loads = DecodeLoadsRead(fb)),
        new(EncodeMemoryOffset,
            Wire.WorkshopResponse.AddActivationMemory, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Memory = DecodeMemoryRead(fb)),
        new(EncodeMotionOffset,
            Wire.WorkshopResponse.AddMotion, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Motion = DecodeMotionRead(fb, state.Bodies, state.Tick, state.Content)),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeRetentions(builder, read.Presentation.Retentions),
            Wire.WorkshopResponse.AddRetentions, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Retentions = DecodeRetentions(fb), ResponseReadPhase.Retention),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeChamberRead(builder, read.ChamberRegions),
            Wire.WorkshopResponse.AddChamberRegions, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Chambers = DecodeChamberRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeFiniteWorkActuatorRead(builder, read.FiniteWorkActuators),
            Wire.WorkshopResponse.AddFiniteWorkActuators, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.FiniteWork = DecodeFiniteWorkActuatorRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeGasStoreRead(builder, read.GasStores),
            Wire.WorkshopResponse.AddGasStores, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Gas = DecodeGasStoreRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeIntegrityRead(builder, read.IntegrityObservers),
            Wire.WorkshopResponse.AddIntegrityObservers, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Integrity = DecodeIntegrityRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeAirflowRead(builder, read.Airflow),
            Wire.WorkshopResponse.AddAirflow, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Airflow = DecodeAirflowRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeCoordinateTravelRead(builder, read.CoordinateTravelObservers),
            Wire.WorkshopResponse.AddCoordinateTravel, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Travel = DecodeCoordinateTravelRead(fb), ResponseReadPhase.Late),
        new(static (FlatBufferBuilder builder, in WorkshopRead read) => EncodeResidenceRead(builder, read.Residences),
            Wire.WorkshopResponse.AddResidences, static (Wire.WorkshopResponse fb, ref ResponseReadState state) => state.Residences = DecodeResidenceRead(fb), ResponseReadPhase.Late),
    ];

    private ref struct ResponseReadState(SimulationEpoch epoch, SimulationTick tick, TickContent content)
    {
        public readonly SimulationEpoch Epoch = epoch;
        public readonly SimulationTick Tick = tick;
        public readonly TickContent Content = content;
        public PhysicsBodyReadSet Bodies;
        public ReadOnlySpan<CaptureLatch> Captures;
        public ReadOnlySpan<ActivationLatch> Activations;
        public ReadOnlySpan<ActivationTimerState> Timers;
        public ReadOnlySpan<EnergyStoreRead> EnergyStores;
        public ReadOnlySpan<ContactWorkRead> ContactWorks;
        public ReadOnlySpan<ElectricalSourceRead> Electrical;
        public ReadOnlySpan<RevoluteDriveTargetRead> DriveTargets;
        public ReadOnlySpan<RopeSpanRead> Ropes;
        public ReadOnlySpan<RopeGuideRead> Guides;
        public ReadOnlySpan<CompliantSurfaceRead> Surfaces;
        public ReadOnlySpan<MechanicalTransmissionRead> Transmissions;
        public ReadOnlySpan<ElectricalLogicRead> Logic;
        public ReadOnlySpan<ActuatorDriveRead> Actuators;
        public ReadOnlySpan<ContactLoadSensorRead> Loads;
        public ReadOnlySpan<ActivationMemory> Memory;
        public PhysicsMotionRead? Motion;
        public ReadOnlySpan<PrismaticRetentionRead> Retentions;
        public PhysicsChamberRead Chambers;
        public PhysicsFiniteWorkActuatorRead FiniteWork;
        public PhysicsGasRead Gas;
        public PhysicsIntegrityRead Integrity;
        public PhysicsAirflowRead Airflow;
        public PhysicsResidenceRead Residences;
        public PhysicsCoordinateTravelRead Travel;
    }

    private static VectorOffset EncodeMemoryOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset memoryOffset = default;
        if (read.Memory.Count > 0)
        {
            Wire.WorkshopResponse.StartActivationMemoryVector(builder, read.Memory.Count);
            for (var i = read.Memory.Count - 1; i >= 0; i--)
            {
                var m = read.Memory[i];
                ActivationMemoryRecord.CreateActivationMemoryRecord(builder, m.Node.Value, (uint)m.Kind, m.Count,
                    m.Last.Ordinal, m.Last.Phase, (uint)m.Phase, m.DueTick, m.PassageSequence.Value,
                    (uint)m.Dispatched.Kind, m.Dispatched.Emitter.Value, m.Dispatched.Time.Ordinal, m.Dispatched.Time.Phase,
                    m.Dispatched.Cause.Source.Value, m.Dispatched.Cause.Body.Value, m.Dispatched.Cause.Collider.Value,
                    m.Dispatched.Cause.Time.Ordinal, m.Dispatched.Cause.Time.Phase, m.Dispatched.Cause.ApproachSpeed.Value,
                    (uint)m.Dispatched.Cause.Kind, m.Previous);
            }
            memoryOffset = builder.EndVector();
        }
        return memoryOffset;
    }

    private static VectorOffset EncodeTimersOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset timersOffset = default;
        if (read.Timers.Count > 0)
        {
            Wire.WorkshopResponse.StartTimersVector(builder, read.Timers.Count);
            for (var i = read.Timers.Count - 1; i >= 0; i--)
            {
                var t = read.Timers[i];
                TimerRecord.CreateTimerRecord(builder, t.Node.Value, (uint)t.Phase, t.StartedTick, t.DueTick, (uint)t.Input.Kind,
                    t.Input.Time.Ordinal, (float)t.Input.Time.Phase, (float)t.Input.Cause.ApproachSpeed.Value, t.Input.Emitter.Value,
                    t.Input.Cause.Source.Value, t.Input.Cause.Body.Value, t.Input.Cause.Collider.Value, t.Input.Cause.Time.Ordinal,
                    (float)t.Input.Cause.Time.Phase, (uint)t.Input.Cause.Kind);
            }
            timersOffset = builder.EndVector();
        }
        return timersOffset;
    }

    private static VectorOffset EncodeActivationsOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset activationsOffset = default;
        if (read.Activations.Count > 0)
        {
            Wire.WorkshopResponse.StartActivationsVector(builder, read.Activations.Count);
            for (var i = read.Activations.Count - 1; i >= 0; i--)
            {
                var a = read.Activations[i];
                ActivationRecord.CreateActivationRecord(builder, a.Node.Value, a.Owner.Value, a.Source.Value, a.Body.Value, a.Collider.Value,
                    (uint)a.Phase, a.EventOrdinal, (float)a.EventPhase, (float)a.ApproachSpeed.Value, (uint)a.Kind, a.Emitter.Value,
                    a.CauseOrdinal, (float)a.CausePhase, (uint)a.CauseKind);
            }
            activationsOffset = builder.EndVector();
        }
        return activationsOffset;
    }

    private static VectorOffset EncodeCapturesOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset capturesOffset = default;
        if (read.Captures.Count > 0)
        {
            Wire.WorkshopResponse.StartCapturesVector(builder, read.Captures.Count);
            for (var i = read.Captures.Count - 1; i >= 0; i--)
            {
                var c = read.Captures[i];
                CaptureLatchRead.CreateCaptureLatchRead(builder, c.Sensor.Value, c.Target.Value, (uint)c.Phase, c.EventOrdinal, c.EventPhase);
            }
            capturesOffset = builder.EndVector();
        }
        return capturesOffset;
    }

    private static VectorOffset EncodeResidenceRead(FlatBufferBuilder builder, PhysicsResidenceRead values)
    {
        Wire.WorkshopResponse.StartResidencesVector(builder, values.Count);
        for (var i = values.Count - 1; i >= 0; i--)
        {
            var value = values[i];
            Wire.ResidenceLevelRead.CreateResidenceLevelRead(builder, value.Sensor.Value, value.Target.Value, (uint)value.Phase,
                value.LatestOrdinal, value.LatestPhase);
        }
        return builder.EndVector();
    }

    private static PhysicsResidenceRead DecodeResidenceRead(Wire.WorkshopResponse response)
    {
        var values = new ResidenceLevelRead[response.ResidencesLength];
        for (var i = 0; i < values.Length; i++)
        {
            var row = Required(response.Residences(i), "residence level read");
            values[i] = new(new(row.Sensor), new(row.Target), ObservationEnum<ResidencePhase>(row.Phase), row.LatestOrdinal,
                row.LatestPhase);
        }
        return new(values);
    }

    private static VectorOffset EncodeBodiesOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset bodiesOffset = default;
        if (read.Bodies.Count > 0)
        {
            Wire.WorkshopResponse.StartBodiesVector(builder, read.Bodies.Count);
            for (var i = read.Bodies.Count - 1; i >= 0; i--)
            {
                var b = read.Bodies[i];
                BodyRead.CreateBodyRead(builder, b.Body.Id.Value,
                    b.Body.Cell.X, b.Body.Cell.Y, b.Body.Cell.Z,
                    b.Body.Local.X, b.Body.Local.Y, b.Body.Local.Z,
                    b.Rotation.X, b.Rotation.Y, b.Rotation.Z, b.Rotation.W,
                    b.LocalCentreOfMass.X, b.LocalCentreOfMass.Y, b.LocalCentreOfMass.Z,
                    b.Body.Velocity.X, b.Body.Velocity.Y, b.Body.Velocity.Z,
                    b.AngularVelocity.X, b.AngularVelocity.Y, b.AngularVelocity.Z,
                    (uint)b.Sleep);
            }
            bodiesOffset = builder.EndVector();
        }
        return bodiesOffset;
    }

    private static VectorOffset EncodeEnergyStoreRead(FlatBufferBuilder builder, in WorkshopRead read)
    {
        Wire.WorkshopResponse.StartEnergyStoresVector(builder, read.EnergyStores.Count);
        for (var i = read.EnergyStores.Count - 1; i >= 0; i--)
        {
            var store = read.EnergyStores[i];
            Wire.EnergyStoreReadRecord.CreateEnergyStoreReadRecord(builder, store.Id.Value, store.Owner.Value,
                store.Balance.Bulk, store.Balance.Remainder, store.CommitSupplied.Value,
                store.CommitReleased.Value, store.Transactions,
                store.Supplied.Value, store.Released.Value);
        }
        return builder.EndVector();
    }

    private static VectorOffset EncodeContactWorksOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        if (read.ContactWorks.Count == 0) return default;
        var rows = new Offset<ContactWorkStoreRecord>[read.ContactWorks.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            var w = read.ContactWorks[i];
            rows[i] = ContactWorkStoreRecord.CreateContactWorkStoreRecord(builder, w.Id.Value, w.Owner.Value, w.OccurrenceCount, w.Store?.Value);
        }
        return Wire.WorkshopResponse.CreateContactWorksVector(builder, rows);
    }

    private static VectorOffset EncodeDriveTargetOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset driveTargetOffset = default;
        if (read.DriveTargets.Count > 0)
        {
            Wire.WorkshopResponse.StartDriveTargetsVector(builder, read.DriveTargets.Count);
            for (var i = read.DriveTargets.Count - 1; i >= 0; i--)
                RevoluteDriveTargetRecord.CreateRevoluteDriveTargetRecord(builder, read.DriveTargets[i].Joint.Value, read.DriveTargets[i].Owner.Value, read.DriveTargets[i].TargetSpeed);
            driveTargetOffset = builder.EndVector();
        }
        return driveTargetOffset;
    }

    private static VectorOffset EncodeElectricalOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset electricalOffset = default;
        if (read.Electrical.Count > 0)
        {
            Wire.WorkshopResponse.StartElectricalVector(builder, read.Electrical.Count);
            for (var i = read.Electrical.Count - 1; i >= 0; i--)
            {
                var e = read.Electrical[i];
                ElectricalSourceRecord.CreateElectricalSourceRecord(builder, e.Id.Value, e.Owner.Value, e.Balance.Bulk, e.Balance.Remainder, e.Transactions, e.Debit.Value, e.Capacity.Value, (byte)e.Enabled, e.Available, (byte)e.Payment,
                    e.ShaftCollected.Value);
            }
            electricalOffset = builder.EndVector();
        }
        return electricalOffset;
    }

    private static VectorOffset EncodeLoadOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset loadOffset = default;
        if (!read.Presentation.Loads.IsEmpty)
        {
            Wire.WorkshopResponse.StartContactLoadsVector(builder, read.Presentation.Loads.Length);
            for (var i = read.Presentation.Loads.Length - 1; i >= 0; i--)
            {
                var l = read.Presentation.Loads[i];
                ContactLoadRecord.CreateContactLoadRecord(builder, l.Sensor.Value, l.Frame.Value, l.Region.Value, l.MeasuredMass, (uint)l.Phase);
            }
            loadOffset = builder.EndVector();
        }
        return loadOffset;
    }

    private static VectorOffset EncodeActuatorOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset actuatorOffset = default;
        if (!read.Presentation.Actuators.IsEmpty)
        {
            Wire.WorkshopResponse.StartActuatorDrivesVector(builder, read.Presentation.Actuators.Length);
            for (var i = read.Presentation.Actuators.Length - 1; i >= 0; i--)
            {
                var a = read.Presentation.Actuators[i];
                var motor = a.Motor.GetValueOrDefault();
                ActuatorDriveRecord.CreateActuatorDriveRecord(builder, a.Slot.Joint, a.Owner.Value, (uint)a.Drive.Kind, a.SupplyClosed,
                    a.MovingContact, a.Coordinate, a.Speed, a.Lower, a.Upper, a.Motor.HasValue,
                    (byte)motor.Phase, (byte)motor.Arrival, motor.CommandSpeed, motor.Holding, motor.HoldCoordinate, motor.Impulse,
                    motor.Work, motor.TickWork);
            }
            actuatorOffset = builder.EndVector();
        }
        return actuatorOffset;
    }

    private static VectorOffset EncodeLogicOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        if (read.Presentation.Logic.IsEmpty) return default;
        var rows = new Offset<ElectricalLogicReadRecord>[read.Presentation.Logic.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var logic = read.Presentation.Logic[i];
            // The read's own immutable words, read in place: the builder copies them and never writes the array.
            var powered = ElectricalLogicReadRecord.CreatePoweredVector(builder,
                System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsArray(logic.Powered)!);
            ElectricalLogicReadRecord.StartElectricalLogicReadRecord(builder);
            ElectricalLogicReadRecord.AddNode(builder, logic.Node.Value);
            ElectricalLogicReadRecord.AddOwner(builder, logic.Owner.Value);
            ElectricalLogicReadRecord.AddInputCount(builder, (uint)logic.InputCount);
            ElectricalLogicReadRecord.AddPowered(builder, powered);
            ElectricalLogicReadRecord.AddSupplied(builder, logic.Supplied);
            ElectricalLogicReadRecord.AddActive(builder, logic.Active);
            rows[i] = ElectricalLogicReadRecord.EndElectricalLogicReadRecord(builder);
        }
        return Wire.WorkshopResponse.CreateElectricalLogicVector(builder, rows);
    }

    private static VectorOffset EncodeSurfaceOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset surfaceOffset = default;
        if (!read.Presentation.Surfaces.IsEmpty)
        {
            var surfaceOffsets = new Offset<Wire.CompliantSurfaceReadRecord>[read.Presentation.Surfaces.Length];
            for (var i = 0; i < read.Presentation.Surfaces.Length; i++)
            {
                var s = read.Presentation.Surfaces[i];
                surfaceOffsets[i] = Wire.CompliantSurfaceReadRecord.CreateCompliantSurfaceReadRecord(builder, s.Frame.Value, s.Deflection);
            }
            surfaceOffset = Wire.WorkshopResponse.CreateCompliantSurfacesVector(builder, surfaceOffsets);
        }
        return surfaceOffset;
    }

    private static VectorOffset EncodeTransmissionOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset transmissionOffset = default;
        if (!read.Presentation.Transmissions.IsEmpty)
        {
            var offsets = new Offset<Wire.MechanicalTransmissionReadRecord>[read.Presentation.Transmissions.Length];
            for (var i = 0; i < read.Presentation.Transmissions.Length; i++)
            {
                var t = read.Presentation.Transmissions[i];
                offsets[i] = Wire.MechanicalTransmissionReadRecord.CreateMechanicalTransmissionReadRecord(
                    builder, t.Transmission.Value, t.Owner.Value, t.Closure, (uint)t.Phase);
            }
            transmissionOffset = Wire.WorkshopResponse.CreateTransmissionsVector(builder, offsets);
        }
        return transmissionOffset;
    }

    private static VectorOffset EncodeGuideOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        VectorOffset guideOffset = default;
        if (!read.Presentation.Guides.IsEmpty)
        {
            var guideOffsets = new Offset<Wire.RopeGuideReadRecord>[read.Presentation.Guides.Length];
            for (var i = 0; i < read.Presentation.Guides.Length; i++)
            {
                var g = read.Presentation.Guides[i];
                guideOffsets[i] = Wire.RopeGuideReadRecord.CreateRopeGuideReadRecord(builder, g.Guide.Value, g.Travel, g.Angle);
            }
            guideOffset = Wire.WorkshopResponse.CreateRopeGuidesVector(builder, guideOffsets);
        }
        return guideOffset;
    }

    private static VectorOffset EncodeRopesOffset(FlatBufferBuilder builder, in WorkshopRead read)
    {
        var ropeOffsets = new Offset<RopeSpanReadRecord>[read.Presentation.Ropes.Length];
        for (var i = 0; i < ropeOffsets.Length; i++)
        {
            var rope = read.Presentation.Ropes[i];
            RopeSpanReadRecord.StartRopeSpanReadRecord(builder);
            RopeSpanReadRecord.AddId(builder, rope.Id.Value); RopeSpanReadRecord.AddRoute(builder, rope.Route.Value);
            RopeSpanReadRecord.AddOrder(builder, rope.Order);
            RopeSpanReadRecord.AddBodyA(builder, rope.BodyA.Value); RopeSpanReadRecord.AddBodyB(builder, rope.BodyB.Value);
            RopeSpanReadRecord.AddAttachmentA(builder, Vec3f.CreateVec3f(builder, rope.AttachmentA.X, rope.AttachmentA.Y, rope.AttachmentA.Z));
            RopeSpanReadRecord.AddAttachmentB(builder, Vec3f.CreateVec3f(builder, rope.AttachmentB.X, rope.AttachmentB.Y, rope.AttachmentB.Z));
            RopeSpanReadRecord.AddMaximumLength(builder, rope.MaximumLength); RopeSpanReadRecord.AddCurrentLength(builder, rope.CurrentLength);
            RopeSpanReadRecord.AddIntegrity(builder, (uint)rope.Integrity); RopeSpanReadRecord.AddState(builder, (uint)rope.State);
            RopeSpanReadRecord.AddCutSpan(builder, rope.CutSpan.Value);
            var lay = rope.Lay;
            RopeSpanReadRecord.AddLay(builder, RopeLayRecord.CreateRopeLayRecord(builder, lay.Start.X, lay.Start.Y, lay.Start.Z,
                lay.End.X, lay.End.Y, lay.End.Z, lay.Length, lay.Centre.X, lay.Centre.Y, lay.Centre.Z, lay.Axis.X, lay.Axis.Y, lay.Axis.Z, lay.Sweep));
            ropeOffsets[i] = RopeSpanReadRecord.EndRopeSpanReadRecord(builder);
        }
        return Wire.WorkshopResponse.CreateRopesVector(builder, ropeOffsets);
    }

    private static VectorOffset EncodeMotionOffset(FlatBufferBuilder builder, in WorkshopRead read) =>
        read.Motion is { } motion ? Wire.WorkshopResponse.CreateMotionVectorBlock(builder, motion.Bytes.ToArray()) : default;

    /// <summary>Encodes into a caller-owned builder (cleared first), so a per-tick publisher reuses one builder's storage.</summary>
    public static byte[] EncodeResponse(WorkshopResponse response, FlatBufferBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ValidateResponseEncoding(response);

        builder.Clear();
        // Every state field is written, a zero one too: the ring's room is measured from an installation, whose states are mostly zero.
        builder.ForceDefaults = true;
        var read = response.Read;
        Offset<CompiledSceneRecord>? constructionOffset = response.Scene is { } construction
            ? EncodeCompiledScene(builder, construction) : null;
        var session = Session(builder, response.Session);
        var families = ResponseFamilies.AsSpan();
        Span<VectorOffset> offsets = stackalloc VectorOffset[families.Length];
        for (var i = 0; i < families.Length; i++)
            offsets[i] = families[i].Encode(builder, in read);

        Wire.WorkshopResponse.StartWorkshopResponse(builder);
        if (constructionOffset.HasValue) Wire.WorkshopResponse.AddScene(builder, constructionOffset.Value);
        if (response.InstalledScene is { } installed) Wire.WorkshopResponse.AddInstalledScene(builder, installed.Value);
        Wire.WorkshopResponse.AddSequence(builder, response.Sequence.Value);
        Wire.WorkshopResponse.AddKind(builder, (ResponseKind)response.Kind);
        Wire.WorkshopResponse.AddOutcome(builder, (CommandOutcome)response.Result.Outcome);
        Wire.WorkshopResponse.AddReason(builder, (byte)response.Result.Reason);
        Wire.WorkshopResponse.AddPhase(builder, (SimulationPhase)response.Phase);
        Wire.WorkshopResponse.AddEpoch(builder, read.Epoch.Value);
        Wire.WorkshopResponse.AddTick(builder, read.Tick.Value);
        Wire.WorkshopResponse.AddRevision(builder, read.Revision.Value);
        Wire.WorkshopResponse.AddPhysicalCommit(builder, Wire.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, read.PhysicalRevision.Value));
        Wire.WorkshopResponse.AddPublication(builder, response.Publication.Value);
        Wire.WorkshopResponse.AddCadence(builder, response.Cadence.Value);
        Wire.WorkshopResponse.AddProjection(builder, response.Projection.Value);
        Wire.WorkshopResponse.AddSession(builder, session);
        for (var i = 0; i < families.Length; i++)
            if (offsets[i].Value != 0)
                families[i].Add(builder, offsets[i]);
        if (response.Memory is { } observed)
            Wire.WorkshopResponse.AddMemory(builder, MemoryObservationRecord.CreateMemoryObservationRecord(builder, observed.UsedBefore,
                observed.UsedAfter, observed.DurationTicks, observed.Frequency, observed.AllocatedBefore, observed.AllocatedAfter,
                observed.CollectionsBefore, observed.CollectionsAfter));
        builder.FinishSizePrefixed(Wire.WorkshopResponse.EndWorkshopResponse(builder).Value, FileIdentifier(WireRootIdentifier.WorkshopResponse));
        return builder.SizedByteArray();
    }

    public static WorkshopResponse DecodeResponse(ReadOnlySpan<byte> bytes, TickContent content = TickContent.Whole)
    {
        try { return DecodeResponseRecord(bytes, content); }
        catch (Exception error) when (error is ArgumentException or OverflowException)
        {
            throw new WireFaultException(WireFaultReason.OutOfRange, "Invalid committed response fields.", error);
        }
    }

    private static WorkshopResponse DecodeResponseRecord(ReadOnlySpan<byte> bytes, TickContent content)
    {
        var fb = Wire.WorkshopResponse.GetRootAsWorkshopResponse(OpenFrame(bytes, WireRootIdentifier.WorkshopResponse, WorkshopResponseVerify.Verify));
        var sequence = new CommandSequence(fb.Sequence);
        var kind = (WorkshopResponseKind)fb.Kind;
        var result = new WorkshopCommandResult((WorkshopCommandOutcome)fb.Outcome, (WorkshopRejection)fb.Reason);
        var phase = (WorkshopSimulationPhase)fb.Phase;
        var publication = new PublicationSequence(fb.Publication);
        var epoch = new SimulationEpoch(fb.Epoch);
        var scene = fb.Scene;
        CompiledSceneId? installed = fb.InstalledScene is { } name ? new(name) : null;
        WorkshopMessages.ValidateResponseHeader(kind, phase, result, sequence, publication, epoch, installed.HasValue);

        var session = RequiredSession(fb.GetSessionArray());
        var tick = new SimulationTick(fb.Tick);
        var read = DecodeResponseRead(fb, epoch, tick, content);
        WorkshopMessages.ValidatePhysicalRead(read);

        WorkshopMemoryMeasurement? memory = fb.Memory is { } r
            ? new(r.UsedBefore, r.UsedAfter, r.DurationTicks, r.Frequency, r.AllocatedBefore, r.AllocatedAfter, r.CollectionsBefore, r.CollectionsAfter)
            : null;
        var response = new WorkshopResponse(sequence, kind, result, phase, read, session,
            publication, new CadenceRevision(fb.Cadence), new ProjectionEpoch(fb.Projection),
            new PulseOrdinal(tick.Value), memory, scene is { } construction ? DecodeCompiledScene(construction) : null, installed);
        WorkshopMessages.ValidateScheduleIdentity(response);
        if (response.Scene is { } ownerConstruction) WorkshopMessages.ValidatePresentationOwners(read, ownerConstruction);
        ValidateMemory(response);
        return response;
    }

    private static WorkshopRead DecodeResponseRead(Wire.WorkshopResponse fb, SimulationEpoch epoch, SimulationTick tick, TickContent content)
    {
        var state = new ResponseReadState(epoch, tick, content);
        var remaining = ResponseFamilies.AsSpan();
        DecodeFamilies(fb, ref state, ref remaining, ResponseReadPhase.Raw);

        var physicalRevision = new PhysicalCommitRevision(Required(fb.PhysicalCommit, "physical commit identity").Value);
        var revision = new AuthorityRevision(fb.Revision);
        var captures = new PhysicsCaptureRead(state.Captures);
        var activations = new PhysicsActivationRead(state.Activations);
        var timers = new PhysicsTimerRead(state.Timers);
        var contactWorks = new PhysicsContactWorkRead(state.ContactWorks);
        var electrical = new PhysicsElectricalRead(state.Electrical);
        var memory = new PhysicsMemoryRead(state.Memory);

        DecodeFamilies(fb, ref state, ref remaining, ResponseReadPhase.Retention);
        var presentation = new PhysicsPresentationRead(state.Actuators, state.Loads, state.Logic, state.Ropes,
            state.Guides, state.Surfaces, state.Transmissions, state.Retentions);
        var driveTargets = new PhysicsDriveTargetRead(state.DriveTargets);
        var energyStores = new PhysicsEnergyStoreRead(state.EnergyStores);

        DecodeFamilies(fb, ref state, ref remaining, ResponseReadPhase.Late);
        return new WorkshopRead(epoch, tick, physicalRevision, state.Bodies, revision, captures, state.Motion,
            activations, timers, contactWorks, electrical, memory, presentation, driveTargets, energyStores,
            state.Chambers, state.FiniteWork, state.Gas, state.Integrity, state.Airflow, state.Travel, state.Residences);
    }

    private static void DecodeFamilies(Wire.WorkshopResponse fb, ref ResponseReadState state,
        ref ReadOnlySpan<ResponseFamily> remaining, ResponseReadPhase phase)
    {
        var next = 0;
        while (next < remaining.Length && remaining[next].Phase == phase)
        {
            remaining[next].Decode(fb, ref state);
            next++;
        }

        remaining = remaining[next..];
    }

    private static PhysicsBodyReadSet DecodeBodiesRead(Wire.WorkshopResponse fb, SimulationEpoch epoch, SimulationTick tick)
    {
        var bodyValues = new PhysicsBodyRead[fb.BodiesLength];
        for (var i = 0; i < bodyValues.Length; i++)
        {
            var b = fb.Bodies(i)!.Value;
            var body = new CanonicalBody(new GpuBodyId(b.Id), epoch.Value, tick.Value,
                new CellOrigin(b.Cell.X, b.Cell.Y, b.Cell.Z), new LocalPosition(b.Local.X, b.Local.Y, b.Local.Z),
                new LinearVelocity(b.Velocity.X, b.Velocity.Y, b.Velocity.Z));
            bodyValues[i] = new PhysicsBodyRead(body, new CanonicalRotation(b.Rotation.X, b.Rotation.Y, b.Rotation.Z, b.Rotation.W),
                new AngularVelocity(b.AngularVelocity.X, b.AngularVelocity.Y, b.AngularVelocity.Z),
                new MetreVector(b.Com.X, b.Com.Y, b.Com.Z),
                ObservationEnum<BodySleepPhase>(b.Sleep));
        }
        return new PhysicsBodyReadSet(bodyValues);
    }

    private static CaptureLatch[] DecodeCapturesRead(Wire.WorkshopResponse fb)
    {
        var latches = new CaptureLatch[fb.CapturesLength];
        for (var i = 0; i < latches.Length; i++)
        {
            var cl = fb.Captures(i)!.Value;
            latches[i] = new CaptureLatch(new GpuSensorId(cl.Sensor), new GpuBodyId(cl.Target), (CaptureLatchPhase)cl.Phase, cl.EventOrdinal, cl.EventPhase);
        }
        return latches;
    }

    private static ActivationLatch[] DecodeActivationsRead(Wire.WorkshopResponse fb)
    {
        var actValues = new ActivationLatch[fb.ActivationsLength];
        for (var i = 0; i < actValues.Length; i++)
        {
            var a = fb.Activations(i)!.Value;
            actValues[i] = new ActivationLatch(new ActivationNodeId(a.Node), new GpuBodyId(a.Owner), (ActivationPhase)a.Phase,
                new GpuEventSourceId(a.Source), new GpuBodyId(a.Body), new GpuColliderId(a.Collider), a.EventOrdinal, a.EventPhase,
                new ContactSpeed(a.ApproachSpeed), (ActivationOccurrenceKind)a.Kind, new ActivationNodeId(a.Emitter),
                a.CauseOrdinal, a.CausePhase, (ActivationCauseKind)a.CauseKind);
        }
        return actValues;
    }

    private static EnergyStoreRead[] DecodeEnergyStoresRead(Wire.WorkshopResponse fb)
    {
        var energyStores = new EnergyStoreRead[fb.EnergyStoresLength];
        for (var i = 0; i < energyStores.Length; i++)
        {
            var value = fb.EnergyStores(i)!.Value;
            energyStores[i] = new(new(value.Id), new(value.Owner), new(value.Bulk, value.Remainder), new(value.Supplied), new(value.Released),
                new(value.CommitSupplied), new(value.CommitReleased), value.Transactions);
        }
        return energyStores;
    }

    private static ContactWorkRead[] DecodeContactWorksRead(Wire.WorkshopResponse fb)
    {
        var stores = new ContactWorkRead[fb.ContactWorksLength];
        for (var i = 0; i < stores.Length; i++)
        {
            var s = fb.ContactWorks(i)!.Value;
            stores[i] = new ContactWorkRead(new GpuContactWorkId(s.Id), new GpuBodyId(s.Owner), s.OccurrenceCount,
                s.Store is { } store ? new EnergyStoreId(store) : null);
        }
        return stores;
    }

    private static ElectricalSourceRead[] DecodeElectricalRead(Wire.WorkshopResponse fb)
    {
        var sources = new ElectricalSourceRead[fb.ElectricalLength];
        for (var i = 0; i < sources.Length; i++)
        {
            var e = fb.Electrical(i)!.Value;
            sources[i] = new ElectricalSourceRead(new ElectricalSourceId(e.Id), new GpuBodyId(e.Owner), new(e.RemainingBulk, e.RemainingRemainder), new Joules(e.Debit), (ElectricalEnable)e.Enabled, e.Transactions, new Joules(e.Capacity),
                ObservationEnum<ElectricalSourcePayment>(e.Payment))
            {
                ShaftCollected = new Joules(e.ShaftCollected),
            };
        }
        return sources;
    }

    private static RevoluteDriveTargetRead[] DecodeDriveTargetsRead(Wire.WorkshopResponse fb)
    {
        var driveTargets = new RevoluteDriveTargetRead[fb.DriveTargetsLength];
        for (var i = 0; i < driveTargets.Length; i++)
        {
            var d = fb.DriveTargets(i)!.Value;
            driveTargets[i] = new RevoluteDriveTargetRead(new RevoluteConstraintId(d.Joint), new GpuBodyId(d.Owner), d.TargetSpeed);
        }
        return driveTargets;
    }

    /// <summary>Each logic read as sent: its input count (a count past the C# range decodes as an invalid count) and powered words. The
    /// presentation read refuses a count below two, a word count other than ⌈count ÷ 32⌉ and a powered bit at or past the count.</summary>
    private static ElectricalLogicRead[] DecodeLogicRead(Wire.WorkshopResponse fb)
    {
        var logicValues = new ElectricalLogicRead[fb.ElectricalLogicLength];
        for (var i = 0; i < logicValues.Length; i++)
        {
            var logic = fb.ElectricalLogic(i)!.Value;
            var powered = new uint[logic.PoweredLength];
            for (var w = 0; w < powered.Length; w++) powered[w] = logic.Powered(w);
            logicValues[i] = new(new(logic.Node), new(logic.Owner), logic.InputCount > int.MaxValue ? -1 : (int)logic.InputCount,
                System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(powered), logic.Supplied, logic.Active);
        }
        return logicValues;
    }

    private static ActuatorDriveRead[] DecodeActuatorsRead(Wire.WorkshopResponse fb)
    {
        var actuatorValues = new ActuatorDriveRead[fb.ActuatorDrivesLength];
        for (var i = 0; i < actuatorValues.Length; i++)
        {
            var a = fb.ActuatorDrives(i)!.Value;
            actuatorValues[i] = new(ActuatorConsumerOf(a.Kind, a.Joint), new(a.Owner), a.SupplyClosed, a.MovingContact, a.Coordinate, a.Speed,
                a.Lower, a.Upper, a.MotorPresent ? new PrismaticMotorRead(
                    ObservationEnum<CuriousContraptions.Abstractions.Mechanical.PrismaticDrivePhase>(a.MotorPhase),
                    a.CommandSpeed, a.Holding, a.HoldCoordinate, a.MotorImpulse, a.MotorWork, a.MotorTickWork,
                    ObservationEnum<CuriousContraptions.Abstractions.Mechanical.DriveArrival>(a.MotorArrival)) : null);
        }
        return actuatorValues;
    }

    private static ContactLoadSensorRead[] DecodeLoadsRead(Wire.WorkshopResponse fb)
    {
        var loadValues = new ContactLoadSensorRead[fb.ContactLoadsLength];
        for (var i = 0; i < loadValues.Length; i++)
        {
            var l = fb.ContactLoads(i)!.Value;
            loadValues[i] = new(new(l.Sensor), new(l.Frame), new(l.Region), l.MeasuredMass, (ContactLoadPhase)l.Phase);
        }
        return loadValues;
    }

    private static PhysicsMotionRead? DecodeMotionRead(Wire.WorkshopResponse fb, PhysicsBodyReadSet bodies, SimulationTick tick, TickContent content)
    {
        // Admission has no preceding motion interval. Committed motion binds to the decoded bodies and tick.
        if (fb.GetMotionBytes() is not { } bytes)
            return tick.Value == 0 ? null
                : throw new WireFaultException(WireFaultReason.MissingField, $"The committed read at tick {tick.Value} has no motion.");
        return PhysicsMotionRead.DecodeRecord(bytes, bodies, tick, content);
    }

    /// <summary>A memory measurement rides only on an applied acknowledgement (the memory query's), and is a valid measurement.</summary>
    private static void ValidateMemory(WorkshopResponse response)
    {
        if (response.Memory is not { } memory) return;
        if (response.Kind != WorkshopResponseKind.Acknowledgement || response.Result.Outcome != WorkshopCommandOutcome.Applied)
            throw new ArgumentException("Only an applied acknowledgement carries a memory measurement.");
        memory.Validate();
    }

    internal static T Required<T>(T? value, string field) where T : struct =>
        value ?? throw new WireFaultException(WireFaultReason.MissingField, $"Missing {field}.");

    private static bool InvalidCancelIdentity(WorkshopCommandIdentity? identity) =>
        identity is { } target && (target.Sequence.Value == 0 || target.Epoch.Value == 0 || target.Cadence.Value == 0 || target.Projection.Value == 0);

    private static void ValidateCommandEncoding(WorkshopCommand command)
    {
        command.Session.Validate();
        var hasScene = command.Kind is WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence;
        command.Scene?.Validate();
        if (!ClosedSet.IsDefined(command.Kind) || !ClosedSet.IsDefined(command.RevisionKind) ||
            (command.RevisionKind == ExpectedRevisionKind.Any && command.Revision.Value != 0) ||
            (command.Kind is WorkshopCommandKind.Construct or WorkshopCommandKind.Save && command.RevisionKind != ExpectedRevisionKind.Exact) ||
            command.Sequence.Value == 0 || hasScene != (command.Scene is not null) ||
            (command.Kind == WorkshopCommandKind.ConfigureRunControl) != command.RunControl.HasValue ||
            command.RunControl is { IsCanonical: false } ||
            (command.Kind == WorkshopCommandKind.CutRope) != command.Cut.HasValue || command.Cut is { Value: 0 } ||
            (command.Kind == WorkshopCommandKind.Initialize
                ? command.Cadence.Value != 0 || command.Projection.Value != 0
                : command.Cadence.Value == 0 || command.Projection.Value == 0) ||
            (command.Kind == WorkshopCommandKind.Cancel) != command.Target.HasValue ||
            InvalidCancelIdentity(command.Target))
            throw new ArgumentException("Unsupported Workshop command.");

    }

    private static WorkshopRunControl? DecodeRunControl(Wire.WorkshopCommand fb)
    {
        WorkshopRunControl? runControl = null;
        if (fb.RunControl is { } r)
        {
            if (r.Owner == 0 || r.Control == 0 ||
                !RunControlValue.TryCreate((RunControlValueKind)r.Kind, (ElectricalEnable)(byte)r.Enable, r.Scalar, out var value))
                throw new WireFaultException(WireFaultReason.OutOfRange,
                    $"The run control names value kind {r.Kind}, enable state {(byte)r.Enable} or a non-finite or non-zero unused scalar, or no owner or row.");
            runControl = new(new GpuBodyId(r.Owner), new RunControlId(r.Control), value);
        }

        return runControl;
    }

    private static void ValidateResponseEncoding(WorkshopResponse response)
    {
        WorkshopMessages.ValidateResponseHeader(response.Kind, response.Phase, response.Result, response.Sequence,
            response.Publication, response.Read.Epoch, response.InstalledScene.HasValue);
        response.Session.Validate();
        if (response.Read.Motion is { HasPaths: false }) throw new ArgumentException("A tick that was read without its paths is not sent on.");
        ValidateMemory(response);
        WorkshopMessages.ValidateScheduleIdentity(response);
        if (response.Scene is { } ownerConstruction) WorkshopMessages.ValidatePresentationOwners(response.Read, ownerConstruction);
        WorkshopMessages.ValidatePhysicalRead(response.Read);

    }

    private static ActivationTimerState[] DecodeTimersRead(Wire.WorkshopResponse fb)
    {
        var timerValues = new ActivationTimerState[fb.TimersLength];
        for (var i = 0; i < timerValues.Length; i++)
        {
            var t = fb.Timers(i)!.Value;
            var timerPhase = (ActivationTimerPhase)t.Phase;
            ActivationOccurrence input = default;
            if (timerPhase == ActivationTimerPhase.Ready && (t.InputKind != 0 || t.InputOrdinal != 0 ||
                t.InputPhase != 0f || t.InputApproachSpeed != 0f || t.InputEmitter != 0 || t.CauseSource != 0 ||
                t.CauseBody != 0 || t.CauseCollider != 0 || t.CauseOrdinal != 0 || t.CausePhase != 0f || t.CauseKind != 0))
                throw new WireFaultException(WireFaultReason.OutOfRange, "Ready timer retained provenance.");
            if (timerPhase != ActivationTimerPhase.Ready)
                input = new ActivationOccurrence((ActivationOccurrenceKind)t.InputKind, new ActivationNodeId(t.InputEmitter),
                    new ActivationTime(t.InputOrdinal, t.InputPhase),
                    new ActivationCause(new GpuEventSourceId(t.CauseSource), new GpuBodyId(t.CauseBody), new GpuColliderId(t.CauseCollider),
                        new ActivationTime(t.CauseOrdinal, t.CausePhase), new ContactSpeed(t.InputApproachSpeed), (ActivationCauseKind)t.CauseKind));
            timerValues[i] = new ActivationTimerState(new ActivationNodeId(t.Node), timerPhase, t.StartedTick, t.DueTick, input);
        }

        return timerValues;
    }

    private static RopeSpanRead[] DecodeRopesRead(Wire.WorkshopResponse fb)
    {
        var ropeValues = new RopeSpanRead[fb.RopesLength];
        for (var i = 0; i < ropeValues.Length; i++)
        {
            var row = Required(fb.Ropes(i), "rope observation");
            var a = Required(row.AttachmentA, "rope attachment A"); var b = Required(row.AttachmentB, "rope attachment B");
            var lay = Required(row.Lay, "rope lay");
            var (start, end, centre, axis) = (lay.Start, lay.End, lay.Centre, lay.Axis);
            ropeValues[i] = new(new(row.Id), new(row.Route), row.Order, new(row.BodyA), new(row.BodyB),
                new(a.X, a.Y, a.Z), new(b.X, b.Y, b.Z), row.MaximumLength, row.CurrentLength,
                (RopeIntegrity)row.Integrity, (RopeState)row.State, new(row.CutSpan),
                new(new(start.X, start.Y, start.Z), new(end.X, end.Y, end.Z), lay.Length, new(centre.X, centre.Y, centre.Z), new(axis.X, axis.Y, axis.Z), lay.Sweep));
        }
        return ropeValues;
    }

    private static RopeGuideRead[] DecodeGuidesRead(Wire.WorkshopResponse fb)
    {
        var guideValues = new RopeGuideRead[fb.RopeGuidesLength];
        for (var i = 0; i < guideValues.Length; i++)
        {
            var row = Required(fb.RopeGuides(i), "rope guide observation");
            guideValues[i] = new(new(row.Guide), row.Travel, row.Angle);
        }
        return guideValues;
    }

    private static CompliantSurfaceRead[] DecodeSurfacesRead(Wire.WorkshopResponse fb)
    {
        var surfaceValues = new CompliantSurfaceRead[fb.CompliantSurfacesLength];
        for (var i = 0; i < surfaceValues.Length; i++)
        {
            var row = Required(fb.CompliantSurfaces(i), "compliant surface observation");
            surfaceValues[i] = new(new(row.Frame), row.Deflection);
        }
        return surfaceValues;
    }

    private static MechanicalTransmissionRead[] DecodeTransmissionsRead(Wire.WorkshopResponse fb)
    {
        var values = new MechanicalTransmissionRead[fb.TransmissionsLength];
        for (var i = 0; i < values.Length; i++)
        {
            var row = Required(fb.Transmissions(i), "mechanical transmission observation");
            values[i] = new(new(row.Transmission), new(row.Owner), row.Closure,
                ObservationEnum<CuriousContraptions.Abstractions.Mechanical.TransmissionEngagementPhase>(row.Phase));
        }
        return values;
    }

    private static ActivationMemory[] DecodeMemoryRead(Wire.WorkshopResponse fb)
    {
        var memoryValues = new ActivationMemory[fb.ActivationMemoryLength];
        for (var i = 0; i < memoryValues.Length; i++)
        {
            var m = fb.ActivationMemory(i)!.Value;
            memoryValues[i] = new ActivationMemory(new ActivationNodeId(m.Node), (ActivationNodeKind)m.Kind, m.Count,
                new ActivationTime(m.LastOrdinal, m.LastPhase), (OscillatorPhase)m.Phase, m.DueTick,
                new((ActivationOccurrenceKind)m.DispatchedKind, new(m.DispatchedEmitter),
                    new(m.DispatchedOrdinal, m.DispatchedPhase),
                    new(new(m.CauseSource), new(m.CauseBody), new(m.CauseCollider),
                        new(m.CauseOrdinal, m.CausePhase), new(m.CauseSpeed), (ActivationCauseKind)m.CauseKind)), new(m.PassageSequence), m.Previous);
        }

        return memoryValues;
    }


}
