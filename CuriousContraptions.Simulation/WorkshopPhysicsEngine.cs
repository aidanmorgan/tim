using System;
using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.Intrinsics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly DrivenSurfaceDeclaration[] _declaredSurfaces;
    private readonly List<SimDrivenSurface> _surfaces = [];

    public WorkshopPhysicsEngine(ReadOnlySpan<DrivenSurfaceDeclaration> surfaces = default)
    {
        _declaredSurfaces = surfaces.ToArray();
    }

    // Story 9R.4: one substep's static-side contact records and the bodies a contact-load row already counted (caller-owned
    // scratch, so ContactLoadSensorTracker allocates nothing per substep).
    private List<ContactPointRecord> _loadContacts = new(64);
    private GpuBodyId[] _loadCounted = new GpuBodyId[64];

    private List<SimBody> _staticBodies = new(16);
    private List<SimBody> _dynamicBodies = new(16);
    private Dictionary<int, SimBody> _allBodies = new(16);
    private List<SimCollider> _colliders = new(32);
    private List<SimJoint> _joints = new(4);
    private List<SimRevoluteJoint> _revoluteJoints = new(4);
    private readonly List<SimMechanicalTransmission> _transmissions = [];
    private readonly List<SimMechanicalTransmission> _couplingPool = new(4);
    private bool _surfacesResolved;
    private bool[] _timedTransmissions = new bool[4];
    private readonly List<SimTensileRoute> _tensile = new(4);
    private readonly List<SimTensileRoute> _tensilePool = new(4);
    private readonly Dictionary<RopeRouteId, List<(int Index, TensileSpanDeclaration Declared, int Offset)>> _tensileRouteSpans = new(4);
    private List<(SimCollider ColA, SimCollider ColB)> _candidatePairs = new(64);
    private List<ContactPoint> _contacts = new(64);
    /// <summary>The wake requests written since the last partition (seam contract 2), and the body slots of this tick's cut spans,
    /// which name bodies before the tick's bodies are read.</summary>
    private readonly WakeRequests _wakes = new();
    private readonly List<int> _cutBodySlots = new(4);
    /// <summary>The driven revolutes whose committed target or supply changed this tick (a re-sent equal value is no change).</summary>
    private readonly List<int> _changedRevoluteDrives = new(4);
    // Scratch for the speculative sphere-contact touch probe (WorkshopCollisionKernels.AdvanceSpeculativeSphereContact).
    private SimCollider _probeCollider = new();
    private readonly List<ContactPoint> _probeContacts = new(4);
    private List<ContactManifold> _manifolds = new(16);
    private List<int> _storeIndices = new(4);
    // Story 9R.5b: per-tick working rows sized from the world's own populations, grown only when a world needs more (per Run).
    private ContactLoadSensorDeclaration[] _loadDeclarations = new ContactLoadSensorDeclaration[4];
    private int[] _loadFrames = new int[4];
    private float[] _loadMass = new float[4];
    // Whether each drive slot (every prismatic, then every revolute) declares a drive, read once per tick to validate the inputs.
    private bool[] _drivenSlots = new bool[4];

    /// <summary>A cleared span of exactly <paramref name="count"/> rows, growing the owned array only when it is too short.</summary>
    internal static Span<T> Scratch<T>(ref T[] array, int count)
    {
        if (count > Array.MaxLength) throw new WorkshopStorageException("Scratch storage is not representable.");
        if (count > 3L * array.Length / 4)
        {
            var capacity = (int)Math.Min(Array.MaxLength, Math.Max(2L * array.Length, (4L * count + 2) / 3));
            if (capacity != array.Length) array = new T[capacity];
        }
        var span = array.AsSpan(0, count); span.Clear();
        return span;
    }

    private List<SimBody> _bodyPool = new(16);
    private List<SimCollider> _colliderPool = new(32);
    private List<SimJoint> _jointPool = new(4);
    private List<SimRevoluteJoint> _revoluteJointPool = new(4);
    private List<ContactManifold> _manifoldPool = new(16);

    /// <summary>One f32 lane of a world record at its named offset (Story 9A.44: every game value in the world is f32).</summary>
    private static float ReadF32(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadSingleLittleEndian(span.Slice(offset, 4));
    private static void WriteF32(Span<byte> span, int offset, float value) => BinaryPrimitives.WriteSingleLittleEndian(span.Slice(offset, 4), value);
    private static Vector3 ReadVector(ReadOnlySpan<byte> span, int offset) =>
        new(ReadF32(span, offset), ReadF32(span, offset + sizeof(float)), ReadF32(span, offset + 2 * sizeof(float)));
    private static void WriteVector(Span<byte> span, int offset, float x, float y, float z)
    {
        WriteF32(span, offset, x); WriteF32(span, offset + sizeof(float), y); WriteF32(span, offset + 2 * sizeof(float), z);
    }
    private static uint ReadU32(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset, 4));
    private static void WriteU32(Span<byte> span, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(offset, 4), value);
    /// <summary>A prismatic constraint frame: its f32 position, then its f32 rotation.</summary>
    private static (Vector3 Position, Quaternion Rotation) ReadConstraintFrame(ReadOnlySpan<byte> span, int offset)
    {
        var rotation = offset + PhysicsGpuAbi.ConstraintFrameRotationOffset;
        return (ReadVector(span, offset), new(ReadF32(span, rotation), ReadF32(span, rotation + PhysicsGpuAbi.RotationYOffset),
            ReadF32(span, rotation + PhysicsGpuAbi.RotationZOffset), ReadF32(span, rotation + PhysicsGpuAbi.RotationWOffset)));
    }

    private static (Vector3 Translation, Quaternion Rotation) ReadPose(ReadOnlySpan<byte> span, int offset)
    {
        var rotation = offset + PhysicsGpuAbi.PoseRotationOffset;
        return (ReadVector(span, offset), new(ReadF32(span, rotation), ReadF32(span, rotation + PhysicsGpuAbi.RotationYOffset),
            ReadF32(span, rotation + PhysicsGpuAbi.RotationZOffset), ReadF32(span, rotation + PhysicsGpuAbi.RotationWOffset)));
    }

    /// <summary>Each trigger the contact of <paramref name="bDyn"/> on its static owner fires this substep. A <c>ContactWork</c>'s release
    /// is L4's (<see cref="Rows.ContactWorkReleases"/>), never this observation's.</summary>
    private static void EmitContactEvents(Span<byte> span, PhysicsWorldLayout layout, SimCollider colStatic, SimBody bDyn, float approach, int substep, uint sourceOrdinal)
    {
        var bStatic = colStatic.Body;
        for (var t = 0; t < layout.Triggers; t++)
        {
            var tOffset = layout.TriggerOffset(t);
            var owner = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerOwnerOffset, 4));
            if (owner != bStatic.BodySlot) continue;
            var rawKind = ReadU32(span, tOffset + PhysicsGpuAbi.TriggerTargetKindOffset);
            var named = ReadU32(span, tOffset + PhysicsGpuAbi.TriggerNamedTargetOffset);
            if (!PhysicsGpuAbi.MatchesTarget(span, in layout, rawKind, named, (uint)bDyn.BodySlot)) continue;
            var threshold = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerThresholdOffset, 4));
            if (approach >= threshold)
            {
                var curCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerCountOffset, 4));
                if (curCount == 0)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerCountOffset, 4), 1);
                    BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerColliderOffset, 4), (uint)colStatic.Index);
                    BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerOrdinalOffset, 4), sourceOrdinal + (uint)substep + 1);
                    WriteF32(span, tOffset + PhysicsGpuAbi.TriggerPhaseOffset, 0f);
                    BinaryPrimitives.WriteSingleLittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerApproachOffset, 4), approach);
                    BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerBodyOffset, 4), (uint)bDyn.BodySlot);
                }
            }
        }
    }

    /// <summary>Evaluates every contact-load row against this substep's contacts through ContactLoadSensorTracker, each contact seen
    /// from its static side, and keeps each row's maximum qualifying mass (Story 9R.4 D2).</summary>
    private void MeasureContactLoads(ReadOnlySpan<ContactLoadSensorDeclaration> rows, ReadOnlySpan<int> frames, Span<float> maximum)
    {
        _loadContacts.Clear();
        foreach (var c in _contacts)
        {
            // ContactPoint.Normal points from B toward A.
            if (c.A.Motion == RigidMotionKind.Static && c.B.Motion == RigidMotionKind.Dynamic)
                _loadContacts.Add(new(new(c.A.Id), new(c.ColA.Id), new(c.B.Id), c.B.Mass, c.Point, -c.Normal, c.Gap, c.MaxImpulse > 0f));
            else if (c.B.Motion == RigidMotionKind.Static && c.A.Motion == RigidMotionKind.Dynamic)
                _loadContacts.Add(new(new(c.B.Id), new(c.ColB.Id), new(c.A.Id), c.A.Mass, c.Point, c.Normal, c.Gap, c.MaxImpulse > 0f));
        }
        _ = Scratch(ref _loadCounted, _loadContacts.Count);
        var records = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_loadContacts);
        for (var row = 0; row < rows.Length; row++)
        {
            var frame = _allBodies[frames[row]];
            maximum[row] = MathF.Max(maximum[row], ContactLoadSensorTracker.Measure(rows[row], frame.Position, frame.Rotation, records, _loadCounted));
        }

    }

    /// <summary>One step from the committed world. Besides the world bytes it reads only the explicit tick inputs: per-source enables,
    /// per-drive-slot switched-supply state (compiled routes × committed switch contacts) and per-revolute-drive target speeds. No
    /// authoring or host state is read.</summary>
    public PhysicsInteractionSnapshot Advance(ReadOnlyMemory<byte> source, Memory<byte> candidate, PhysicsTickInputs inputs, PhysicsInteractionSnapshot committedInteractions)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(committedInteractions);
        inputs.ValidateOperation(WorkshopGpuOperation.Advance);
        var captureStates=committedInteractions.Captures.ToBuilder();
        var workStates=committedInteractions.Works.ToBuilder();
        _ = PhysicsGpuAbi.ReadFailure(source.Span);
        if (source.Length != PhysicsGpuAbi.ByteLength(source.Span) || candidate.Length != source.Length)
            throw new ArgumentException("The candidate world must have its committed world's exact length.");
        source.CopyTo(candidate);
        var span = candidate.Span;
        // Story 9R.5b: every table offset is this world's own (its header's populations); no table has a fixed capacity.
        var layout = PhysicsGpuAbi.Layout(span);
        _wakes.Clear();
        _cutBodySlots.Clear();
        _changedRevoluteDrives.Clear();
        ApplyCuts(span, layout, inputs);
        // Motion is a closed ABI discriminant. Refuse the entire candidate before clocks,
        // bodies or solver state advance; every downstream motion value is typed.
        for (var slot = 0; slot < layout.Bodies; slot++)
        {
            var motion = (RigidMotionKind)ReadU32(span, layout.BodyOffset(slot) + PhysicsGpuAbi.BodyMotionOffset);
            if (Enum.IsDefined(motion)) continue;
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderStatusOffset, 4), (uint)PhysicsCandidateStatus.Invalid);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderFailureOffset, 4), (uint)PhysicsFailure.InvalidDeclaration);
            return committedInteractions;
        }

        // Story 10.1: the collider shape is a closed set. A world carrying an undefined shape is an invalid declaration, refused
        // before anything is stepped (the candidate is the source with only its status and failure set); the tick path below is
        // total over the admitted shapes.
        for (var c = 0; c < layout.Colliders; c++)
        {
            var shape = (ShapeKind)ReadU32(span, layout.ColliderOffset(c) + PhysicsGpuAbi.ColliderShapeOffset);
            if (Enum.IsDefined(shape)) continue;
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderStatusOffset, 4), (uint)PhysicsCandidateStatus.Invalid);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderFailureOffset, 4), (uint)PhysicsFailure.InvalidDeclaration);
            return committedInteractions;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderStatusOffset, 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderFailureOffset, 4), 0);

        var physicalRevision = PhysicsGpuAbi.ReadPhysicalRevision(span);
        if (!physicalRevision.TryAdvance(out var nextPhysicalRevision))
            throw new ArgumentException("Physical commit identity exhausted.");
        BinaryPrimitives.WriteUInt64LittleEndian(span[PhysicsGpuAbi.HeaderPhysicalRevisionOffset..], nextPhysicalRevision.Value);
        var currentTick = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(PhysicsGpuAbi.HeaderTickOffset, 8));
        BinaryPrimitives.WriteUInt64LittleEndian(span.Slice(PhysicsGpuAbi.HeaderTickOffset, 8), currentTick + 1);

        var sourceOrdinal = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderSourceOrdinalOffset, 4));

        PrepareTickSupply(span, layout, inputs);

        var cadence = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderCadenceOffset, 4));
        var steps = cadence == 1 ? 8 : (cadence == 2 ? 4 : 2);
        var nextOrdinal = sourceOrdinal + (uint)steps;
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderSourceOrdinalOffset, 4), nextOrdinal);

        var bodyCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderBodyCountOffset, 4));
        var colliderCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderColliderCountOffset, 4));
        var dynamicCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderDynamicCountOffset, 4));

        var motionOffset = layout.MotionOffset;
        WriteU32(span, motionOffset + PhysicsMotionRead.CountOffset, (uint)(dynamicCount * (uint)steps));
        WriteU32(span, motionOffset + PhysicsMotionRead.SubstepsOffset, (uint)steps);
        WriteU32(span, motionOffset + PhysicsMotionRead.FirstOrdinalOffset, sourceOrdinal);
        WriteU32(span, motionOffset + PhysicsMotionRead.LastOrdinalOffset, nextOrdinal);

        var triggerCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderTriggerCountOffset, 4));
        for (var t = 0; t < triggerCount; t++)
        {
            var tOffset = layout.TriggerOffset(t);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(tOffset + PhysicsGpuAbi.TriggerCountOffset, 4), 0);
            span.Slice(tOffset + PhysicsGpuAbi.TriggerColliderOffset, PhysicsGpuAbi.TriggerPaddingOffset - PhysicsGpuAbi.TriggerColliderOffset).Clear();
        }

        ReadSourceTables(span, layout, inputs, bodyCount, colliderCount, currentTick, steps);
        RequestTickWakes();
        PreparePhysicalRequests(inputs, span, layout);
        // Story 9R.4: every compiled contact-load row, read once per tick. A row's tick measurement is the maximum qualifying mass
        // of its substeps (D2), written over the copied source state so a removed body reads Empty on the very next tick.
        var loadRows = layout.ContactLoads;
        Span<ContactLoadSensorDeclaration> loadDeclarations = Scratch(ref _loadDeclarations, loadRows);
        Span<int> loadFrames = Scratch(ref _loadFrames, loadRows);
        Span<float> loadMass = Scratch(ref _loadMass, loadRows);
        for (var row = 0; row < loadRows; row++)
        {
            loadDeclarations[row] = PhysicsGpuAbi.ReadContactLoadDeclaration(span, row);
            loadFrames[row] = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(
                layout.ContactLoadOffset(row) + PhysicsGpuAbi.ContactLoadFrameOffset, 4));
            loadMass[row] = 0f;
        }

        AdvanceSubsteps(span, layout, inputs, steps, sourceOrdinal, loadDeclarations, loadFrames, loadMass, workStates);
        CarryLateWakes();
        for (var row = 0; row < loadRows; row++)
        {
            var record = span.Slice(layout.ContactLoadOffset(row), PhysicsGpuAbi.ContactLoadSensorBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.ContactLoadPhaseOffset..], (uint)loadDeclarations[row].PhaseOf(loadMass[row]));
            BinaryPrimitives.WriteSingleLittleEndian(record[PhysicsGpuAbi.ContactLoadMassOffset..], loadMass[row]);
        }

        EvaluateChambers(span, in layout);
        EvaluateClearances(span, layout);
        CommitResidence(span, layout, committedInteractions, captureStates, sourceOrdinal, nextOrdinal);
        foreach (var b in _dynamicBodies)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(b.BodyOffset + PhysicsGpuAbi.BodyCellOffset, 4), b.CellX);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(b.BodyOffset + PhysicsGpuAbi.BodyCellOffset + sizeof(int), 4), b.CellY);
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(b.BodyOffset + PhysicsGpuAbi.BodyCellOffset + 2 * sizeof(int), 4), b.CellZ);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodyLocalOffset, b.LocalX, b.LocalY, b.LocalZ);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodyRotationOffset, b.Qx, b.Qy, b.Qz);
            WriteF32(span, b.BodyOffset + PhysicsGpuAbi.BodyRotationOffset + PhysicsGpuAbi.VectorBytes, b.Qw);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodyVelocityOffset, b.Vx, b.Vy, b.Vz);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodyAngularVelocityOffset, b.Wx, b.Wy, b.Wz);
            WriteU32(span, b.BodyOffset + PhysicsGpuAbi.BodySleepPhaseOffset, (uint)(b.Asleep ? BodySleepPhase.Asleep : BodySleepPhase.Awake));
            WriteU32(span, b.BodyOffset + PhysicsGpuAbi.BodySleepSubstepsOffset, (uint)b.SleepSubsteps);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodySleepForceOffset, b.SleepForce.X, b.SleepForce.Y, b.SleepForce.Z);
            WriteVector(span, b.BodyOffset + PhysicsGpuAbi.BodySleepTorqueOffset, b.SleepTorque.X, b.SleepTorque.Y, b.SleepTorque.Z);
            WriteF32(span, b.BodyOffset + PhysicsGpuAbi.BodySleepMidSpeedOffset, b.SleepMidSpeed);
            WriteF32(span, b.BodyOffset + PhysicsGpuAbi.BodySleepMidSpinOffset, b.SleepMidSpin);
        }
        return new(captureStates.ToImmutable(),workStates.ToImmutable());
    }

    /// <summary>Reads the tick's L1 source tables from the candidate world: bodies, colliders, span routes, joints, clipped extrusions,
    /// transmission closures and transmissions, once per tick at the head of <see cref="Advance"/>.</summary>
    private void ReadSourceTables(Span<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs, uint bodyCount,
        uint colliderCount, ulong currentTick, int steps)
    {
        _staticBodies.Clear();
        _dynamicBodies.Clear();
        var revoluteJointMap = _surfacesResolved ? null : new Dictionary<RevoluteConstraintId, SimRevoluteJoint>();
        _allBodies.Clear();

        ReadBodies(span, layout, bodyCount);
        ReadColliders(span, layout, colliderCount);
        ReadTensileRoutes(span, layout);
        ReadPrismatics(span, layout, inputs);
        BindExtrusions(span, layout);
        ReadRevolutes(span, layout, inputs, revoluteJointMap);
        AdvanceTransmissionClosures(span, layout, inputs, checked(currentTick * (ulong)steps), checked((currentTick + 1) * (ulong)steps));
        ReadTransmissions(span, layout);
    }

    /// <summary>The tick's L2T wake requests, once its bodies are read: every body a cut span joined (<see cref="WakeCause.Removal"/>)
    /// and the bodies of every driven revolute whose committed target or supply changed (<see cref="WakeCause.DriveCommand"/>).</summary>
    private void RequestTickWakes()
    {
        foreach (var slot in _cutBodySlots) _wakes.Add(_allBodies[slot], WakeCause.Removal);
        foreach (var index in _changedRevoluteDrives)
        {
            _wakes.Add(_revoluteJointPool[index].A, WakeCause.DriveCommand);
            _wakes.Add(_revoluteJointPool[index].B, WakeCause.DriveCommand);
        }
    }

    /// <summary>The requests written after the tick's last partition (an L8 producer at its last substep) wake their bodies in the
    /// committed world: each named body is committed awake with a fresh count, so the next tick's partition wakes its component.</summary>
    private void CarryLateWakes()
    {
        foreach (var request in _wakes.Pending)
        {
            var body = _allBodies[(int)request.Body];
            body.Asleep = false;
            body.SleepSubsteps = 0;
            body.SleepForce = body.SleepTorque = Vector3.Zero;
            body.SleepMidSpeed = body.SleepMidSpin = 0f;
        }
        _wakes.Clear();
    }

    /// <summary>Marks each cut span's route cut, recording the body slots its spans join for the tick's wake requests.</summary>
    private void ApplyCuts(Span<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        foreach (var cut in inputs.Cuts)
        {
            var route = default(RopeRouteId);
            for (var i = 0; i < layout.TensileSpans; i++)
            {
                var declared = PhysicsGpuAbi.ReadTensileSpan(span, i);
                if (declared.Id == cut) route = declared.Route;
            }
            if (route.Value == 0) throw new ArgumentException("Unknown cut span.");
            for (var i = 0; i < layout.TensileSpans; i++)
            {
                if (PhysicsGpuAbi.ReadTensileSpan(span, i).Route != route) continue;
                var offset = layout.TensileSpanOffset(i);
                _cutBodySlots.Add((int)ReadU32(span, offset + PhysicsGpuAbi.TensileBodyAOffset));
                _cutBodySlots.Add((int)ReadU32(span, offset + PhysicsGpuAbi.TensileBodyBOffset));
                BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + PhysicsGpuAbi.TensileIntegrityOffset)..], (uint)RopeIntegrity.Cut);
                BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + PhysicsGpuAbi.TensileCutSpanOffset)..], cut.Value);
                WriteF32(span, offset + PhysicsGpuAbi.TensileImpulseOffset, 0f);
            }
        }

    }

    private void ReadBodies(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, uint bodyCount)
    {
        for (var slot = 0; slot < bodyCount; slot++)
        {
            var bodyOffset = layout.BodyOffset(slot);
            var motion = (RigidMotionKind)ReadU32(span, bodyOffset + PhysicsGpuAbi.BodyMotionOffset);
            var bodyIdLow = ReadU32(span, bodyOffset + PhysicsGpuAbi.RecordIdentityOffset);
            var bodyIdHigh = ReadU32(span, bodyOffset + PhysicsGpuAbi.RecordIdentityOffset + sizeof(uint));
            var id = ((ulong)bodyIdHigh << 32) | bodyIdLow;

            var cellX = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(bodyOffset + PhysicsGpuAbi.BodyCellOffset, 4));
            var cellY = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(bodyOffset + PhysicsGpuAbi.BodyCellOffset + sizeof(int), 4));
            var cellZ = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(bodyOffset + PhysicsGpuAbi.BodyCellOffset + 2 * sizeof(int), 4));
            var local = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyLocalOffset);
            var (localX, localY, localZ) = (local.X, local.Y, local.Z);
            var rotationXyz = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyRotationOffset);
            var (qx, qy, qz) = (rotationXyz.X, rotationXyz.Y, rotationXyz.Z);
            var qw = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyRotationOffset + PhysicsGpuAbi.VectorBytes);

            var px = (cellX + localX) / 16.0f;
            var py = (cellY + localY) / 16.0f;
            var pz = (cellZ + localZ) / 16.0f;

            while (_bodyPool.Count <= slot) _bodyPool.Add(new SimBody());
            var b = _bodyPool[slot];
            b.BodySlot = slot;
            b.ContactWork = 0f;
            b.BodyOffset = bodyOffset;
            b.BodyIdLow = bodyIdLow;
            b.BodyIdHigh = bodyIdHigh;
            b.Id = id;
            b.CellX = cellX; b.CellY = cellY; b.CellZ = cellZ;
            b.LocalX = localX; b.LocalY = localY; b.LocalZ = localZ;
            b.Px = px; b.Py = py; b.Pz = pz;
            b.Cmx = px; b.Cmy = py; b.Cmz = pz;
            b.Qx = qx; b.Qy = qy; b.Qz = qz; b.Qw = qw;
            b.TickStartRotation = b.Rotation;
            b.TickRelativeRotation = Quaternion.Identity;
            b.Motion = motion;

            if (motion == RigidMotionKind.Static)
            {
                // A pooled body may last have been dynamic (another world): a static body has no motion, and the
                // contact rows (rolling, prismatic frames) read its velocities directly.
                b.Vx = b.Vy = b.Vz = b.Wx = b.Wy = b.Wz = 0f;
                _staticBodies.Add(b);
                _allBodies[slot] = b;
            }
            else
            {
                var velocity = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyVelocityOffset);
                var angular = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyAngularVelocityOffset);
                var (vx, vy, vz) = (velocity.X, velocity.Y, velocity.Z);
                var (wx, wy, wz) = (angular.X, angular.Y, angular.Z);

                var mass = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyMassOffset);
                var drag = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyDragOffset);
                var gravity = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyGravityOffset);
                var (gx, gy, gz) = (gravity.X, gravity.Y, gravity.Z);

                var comLocal = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyCentreOfMassOffset);

                var frame = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodyPrincipalFrameOffset);
                var principal = new Quaternion(frame, ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyPrincipalFrameOffset + PhysicsGpuAbi.VectorBytes));

                var ix = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyPrincipalInertiaOffset);
                var iy = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyPrincipalInertiaOffset + PhysicsGpuAbi.PrincipalInertiaBytes);
                var iz = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodyPrincipalInertiaOffset + 2 * PhysicsGpuAbi.PrincipalInertiaBytes);

                var invI = new Vector3(
                    float.IsFinite(ix) && ix > 0f ? 1f / ix : 0f,
                    float.IsFinite(iy) && iy > 0f ? 1f / iy : 0f,
                    float.IsFinite(iz) && iz > 0f ? 1f / iz : 0f);

                b.Vx = vx; b.Vy = vy; b.Vz = vz;
                b.Wx = wx; b.Wy = wy; b.Wz = wz;
                b.Mass = mass; b.InvMass = 1.0f / mass;
                b.Gx = gx; b.Gy = gy; b.Gz = gz;
                b.Drag = drag;
                b.ComLocal = comLocal; b.Principal = principal;
                b.InvI = invI;
                b.DynamicIndex = _dynamicBodies.Count;
                b.Asleep = (BodySleepPhase)ReadU32(span, bodyOffset + PhysicsGpuAbi.BodySleepPhaseOffset) == BodySleepPhase.Asleep;
                b.SleepSubsteps = (int)ReadU32(span, bodyOffset + PhysicsGpuAbi.BodySleepSubstepsOffset);
                b.SleepForce = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodySleepForceOffset);
                b.SleepTorque = ReadVector(span, bodyOffset + PhysicsGpuAbi.BodySleepTorqueOffset);
                b.SleepMidSpeed = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodySleepMidSpeedOffset);
                b.SleepMidSpin = ReadF32(span, bodyOffset + PhysicsGpuAbi.BodySleepMidSpinOffset);

                WorkshopCollisionKernels.UpdateDynamicFrame(b);
                _dynamicBodies.Add(b);
                _allBodies[slot] = b;
            }
        }

    }

    private void ReadColliders(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, uint colliderCount)
    {
        _colliders.Clear();
        foreach (var body in _allBodies.Values) body.HasParticipatingMaterial = false;
        for (var c = 0; c < colliderCount; c++)
        {
            var colliderOffset = layout.ColliderOffset(c);
            var bodySlot = (int)ReadU32(span, colliderOffset + PhysicsGpuAbi.ColliderBodyOffset);
            var materialSlot = (int)ReadU32(span, colliderOffset + PhysicsGpuAbi.ColliderMaterialOffset);
            var shapeKind = (ShapeKind)ReadU32(span, colliderOffset + PhysicsGpuAbi.ColliderShapeOffset);

            var translation = ReadVector(span, colliderOffset + PhysicsGpuAbi.ColliderPoseOffset);
            var (tx, ty, tz) = (translation.X, translation.Y, translation.Z);
            var rotationOffset = colliderOffset + PhysicsGpuAbi.ColliderPoseOffset + PhysicsGpuAbi.PoseRotationOffset;
            var rq = ReadVector(span, rotationOffset);
            var (rqx, rqy, rqz) = (rq.X, rq.Y, rq.Z);
            var rqw = ReadF32(span, rotationOffset + PhysicsGpuAbi.VectorBytes);
            var radius = ReadF32(span, colliderOffset + PhysicsGpuAbi.ColliderRadiusOffset);
            var extents = ReadVector(span, colliderOffset + PhysicsGpuAbi.ColliderHalfExtentsOffset);
            var (hx, hy, hz) = (extents.X, extents.Y, extents.Z);

            var materialOffset = layout.MaterialOffset(materialSlot);
            var restitution = ReadF32(span, materialOffset + PhysicsGpuAbi.MaterialRestitutionOffset);
            var bounceThreshold = ReadF32(span, materialOffset + PhysicsGpuAbi.MaterialBounceThresholdOffset);
            var friction = ReadF32(span, materialOffset + PhysicsGpuAbi.MaterialFrictionOffset);
            var rollingResistance = ReadF32(span, materialOffset + PhysicsGpuAbi.MaterialRollingResistanceOffset);

            if (!_allBodies.TryGetValue(bodySlot, out var body)) continue;

            while (_colliderPool.Count <= c) _colliderPool.Add(new SimCollider());
            var collider = _colliderPool[c];
            collider.Index = c;
            collider.Id = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(colliderOffset + PhysicsGpuAbi.RecordIdentityOffset, 8));
            collider.BodySlot = bodySlot;
            collider.Body = body;
            collider.Participation = (CollisionParticipation)ReadU32(span, colliderOffset + PhysicsGpuAbi.ColliderParticipationOffset);
            body.HasParticipatingMaterial |= collider.Participation == CollisionParticipation.Enabled;
            collider.Extrusion = null;
            collider.MaterialSlot = materialSlot;
            collider.Shape = shapeKind;
            collider.Tx = tx; collider.Ty = ty; collider.Tz = tz;
            collider.Rq = (rqx == 0f && rqy == 0f && rqz == 0f) ? Quaternion.Identity : new Quaternion(rqx, rqy, rqz, rqw);
            collider.Radius = radius;
            collider.Hx = hx; collider.Hy = hy; collider.Hz = hz;
            collider.Restitution = restitution;
            collider.BounceThreshold = bounceThreshold;
            collider.Friction = friction;
            collider.RollingResistance = rollingResistance;

            WorkshopCollisionKernels.RefreshCollider(collider);
            _colliders.Add(collider);


        }

    }

    private void ReadTensileRoutes(ReadOnlySpan<byte> span, PhysicsWorldLayout layout)
    {
        _joints.Clear();
        _revoluteJoints.Clear();
        _tensile.Clear();
        var routeSpans = _tensileRouteSpans;
        foreach (var prior in routeSpans.Values) prior.Clear();
        for (var index = 0; index < layout.TensileSpans; index++)
        {
            var declared = PhysicsGpuAbi.ReadTensileSpan(span, index);
            var offset = layout.TensileSpanOffset(index);
            if (!routeSpans.TryGetValue(declared.Route, out var list))
                routeSpans.Add(declared.Route, list = new(4));
            list.Add((index, declared, offset));
        }

        var routeIndex = 0;
        foreach (var (_, list) in routeSpans)
        {
            if (list.Count == 0) continue;
            list.Sort((x, y) => x.Declared.Order.CompareTo(y.Declared.Order));
            while (_tensilePool.Count <= routeIndex) _tensilePool.Add(new());
            var route = _tensilePool[routeIndex++];

            var span0 = list[0];
            var lastSpan = list[^1];

            route.A = _allBodies[(int)ReadU32(span, span0.Offset + PhysicsGpuAbi.TensileBodyAOffset)];
            route.B = _allBodies[(int)ReadU32(span, lastSpan.Offset + PhysicsGpuAbi.TensileBodyBOffset)];
            route.LocalA = span0.Declared.LocalA;
            route.LocalB = lastSpan.Declared.LocalB;

            route.Guides.Clear();
            for (var i = 0; i < list.Count - 1; i++)
            {
                var body = _allBodies[(int)ReadU32(span, list[i].Offset + PhysicsGpuAbi.TensileBodyBOffset)];
                route.Guides.Add(new(body, list[i].Declared.GuideRadius, list[i].Declared.GuideOffset));
            }

            route.Maximum = 0f;
            route.Complete = true;
            route.Cut = false;
            route.Offsets.Clear();

            for (var i = 0; i < list.Count; i++)
            {
                var item = list[i];
                route.Offsets.Add(item.Offset);
                route.Maximum += item.Declared.MaximumLength;
                if (!item.Declared.Complete) route.Complete = false;
                if (ReadU32(span, item.Offset + PhysicsGpuAbi.TensileIntegrityOffset) == (uint)RopeIntegrity.Cut)
                    route.Cut = true;
            }

            route.Impulse = ReadF32(span, span0.Offset + PhysicsGpuAbi.TensileImpulseOffset);
            route.Travel = ReadF32(span, span0.Offset + PhysicsGpuAbi.TensileTravelOffset);
            _tensile.Add(route);
        }
    }

    private void ReadPrismatics(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        for (var index = 0; index < layout.Prismatics; index++)
        {
            var prismaticOffset = layout.PrismaticOffset(index);
            var aSlot = (int)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticBodyAOffset);
            var bSlot = (int)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticBodyBOffset);

            var (pa, qa) = ReadConstraintFrame(span, prismaticOffset + PhysicsGpuAbi.PrismaticFrameAOffset);
            var (pb, qb) = ReadConstraintFrame(span, prismaticOffset + PhysicsGpuAbi.PrismaticFrameBOffset);
            var lower = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticLowerOffset);
            var upper = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticUpperOffset);
            var stiffness = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticStiffnessOffset);
            var damping = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDampingOffset);
            var collision = ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticCollisionOffset);

            while (_jointPool.Count <= index) _jointPool.Add(new SimJoint());
            var joint = _jointPool[index];
            joint.Offset = prismaticOffset;
            joint.Retention = null;
            joint.A = _allBodies[aSlot];
            joint.B = _allBodies[bSlot];
            joint.Pa = pa; joint.Qa = qa; joint.Pb = pb; joint.Qb = qb;
            joint.Lower = lower; joint.Upper = upper;
            joint.Stiffness = stiffness;
            joint.Damping = damping;
            joint.Collision = collision;
            joint.SupplyClosed = inputs.Supplied(index);
            joint.DriveKind = (PrismaticDriveKind)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveKindOffset);
            joint.Drive = new(new(BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(prismaticOffset + PhysicsGpuAbi.RecordIdentityOffset, 8))),
                ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveTargetOffset),
                ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveMaxSpeedOffset),
                ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveStoppingAccelerationOffset),
                ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveMaxEffortOffset),
                ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticDriveMaxPowerOffset),
                (PrismaticTargetSelection)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticSelectionOffset),
                (PrismaticInactiveResponse)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticInactiveOffset),
                new(BinaryPrimitives.ReadUInt64LittleEndian(span[(prismaticOffset + PhysicsGpuAbi.PrismaticPositiveOffset)..])),
                new(BinaryPrimitives.ReadUInt64LittleEndian(span[(prismaticOffset + PhysicsGpuAbi.PrismaticNegativeOffset)..])));
            joint.Command = PrismaticCommand.Hold;
            foreach (var command in inputs.PrismaticCommands)
                if (command.Joint == joint.Drive.Joint) joint.Command = command.Command;
            joint.CommandSpeed = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticCommandSpeedOffset);
            joint.HoldCoordinate = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticHoldCoordinateOffset);
            joint.Holding = ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticHoldingOffset) != 0;
            joint.Work = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticWorkOffset);
            joint.TickWork = 0f;
            joint.Phase = (PrismaticDrivePhase)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticPhaseOffset);
            joint.Arrival = (DriveArrival)ReadU32(span, prismaticOffset + PhysicsGpuAbi.PrismaticArrivalOffset);
            joint.ArrivalTarget = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticArrivalTargetOffset);
            joint.MovingContact = false;

            for (var imp = 0; imp < PhysicsGpuAbi.PrismaticRowCount; imp++)
                joint.Impulses[imp] = ReadF32(span, prismaticOffset + PhysicsGpuAbi.PrismaticImpulseOffset + imp * 4);

            _joints.Add(joint);
        }

    }

    private void ReadRevolutes(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs, Dictionary<RevoluteConstraintId, SimRevoluteJoint>? revoluteJointMap)
    {
        var revoluteCount = layout.Revolutes;
        for (var index = 0; index < revoluteCount; index++)
        {
            var revoluteOffset = layout.RevoluteOffset(index);
            var aSlot = (int)ReadU32(span, revoluteOffset + PhysicsGpuAbi.RevoluteBodyAOffset);
            var bSlot = (int)ReadU32(span, revoluteOffset + PhysicsGpuAbi.RevoluteBodyBOffset);

            var (pa, qa) = ReadConstraintFrame(span, revoluteOffset + PhysicsGpuAbi.RevoluteFrameAOffset);
            var (pb, qb) = ReadConstraintFrame(span, revoluteOffset + PhysicsGpuAbi.RevoluteFrameBOffset);
            var lower = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteLowerOffset);
            var upper = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteUpperOffset);
            var stiffness = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteStiffnessOffset);
            var damping = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteDampingOffset);
            var frictionTorque = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteFrictionTorqueOffset);
            var collision = ReadU32(span, revoluteOffset + PhysicsGpuAbi.RevoluteCollisionOffset);

            while (_revoluteJointPool.Count <= index) _revoluteJointPool.Add(new SimRevoluteJoint());
            var joint = _revoluteJointPool[index];
            if (revoluteJointMap is not null)
            {
                var revoluteId = new RevoluteConstraintId(BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(revoluteOffset + PhysicsGpuAbi.RecordIdentityOffset, 8)));
                revoluteJointMap.Add(revoluteId, joint);
            }
            joint.Offset = revoluteOffset;
            joint.A = _allBodies[aSlot];
            joint.B = _allBodies[bSlot];
            joint.Pa = pa; joint.Qa = qa; joint.Pb = pb; joint.Qb = qb;
            joint.Lower = lower; joint.Upper = upper;
            joint.Stiffness = stiffness;
            joint.Damping = damping;
            joint.FrictionTorque = frictionTorque;
            joint.Travel = (RevoluteTravel)ReadU32(span, revoluteOffset + PhysicsGpuAbi.RevoluteTravelKindOffset);
            // An undriven record's drive values are zero, so its drive row is bounded to [0, 0].
            joint.DriveTargetSpeed = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteDriveTargetSpeedOffset);
            joint.DriveMaxTorque = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteDriveMaxTorqueOffset);
            joint.DriveMaxSpeed = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteDriveMaxSpeedOffset);
            // Revolute supply slots follow the prismatic ones (CompiledSupplyGraph's drive-slot order).
            joint.SupplyClosed = inputs.Supplied(layout.Prismatics + index);
            if ((ReadU32(span, revoluteOffset + PhysicsGpuAbi.RevoluteSuppliedOffset) != 0) != joint.SupplyClosed &&
                !_changedRevoluteDrives.Contains(index))
                _changedRevoluteDrives.Add(index);
            joint.TravelAngle = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteTravelOffset);
            joint.Work = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteWorkOffset);
            joint.Collision = collision;

            for (var imp = 0; imp < PhysicsGpuAbi.RevoluteRowCount; imp++)
                joint.Impulses[imp] = ReadF32(span, revoluteOffset + PhysicsGpuAbi.RevoluteImpulseOffset + imp * 4);

            _revoluteJoints.Add(joint);
        }

        // Resolve the admitted topology once per epoch. The referenced pool objects above
        // refresh from committed state every tick; each row and its scratch remain owned here.
        if (revoluteJointMap is not null)
        {
            foreach (var declaration in _declaredSurfaces)
            {
                var collider = _colliders.Single(value => value.Id == declaration.Collider.Value);
                _surfaces.Add(new SimDrivenSurface
                {
                    Collider = collider, Source = revoluteJointMap[declaration.Source], Face = declaration.Face,
                    LocalDirection = declaration.LocalDirection, TravelPerRadian = declaration.TravelPerRadian
                });
            }
            _surfacesResolved = true;
        }
    }

    /// <summary>Binds a transmission coordinate to the engine's joint of its kind at a slot.</summary>
    internal delegate void CoordinateBinder(WorkshopPhysicsEngine engine, SimConstraintCoordinate coordinate, int slot);

    /// <summary>The coordinate binding table: one row per <see cref="CoordinateKind"/>, read for every transmission each tick.</summary>
    internal static readonly DenseRoutes<CoordinateKind, CoordinateBinder> CoordinateBindings = new(new Dictionary<CoordinateKind, CoordinateBinder>
    {
        { CoordinateKind.Prismatic, static (engine, coordinate, slot) => coordinate.Bind(engine._joints[slot]) },
        { CoordinateKind.Revolute, static (engine, coordinate, slot) => coordinate.Bind(engine._revoluteJoints[slot]) },
    });

    private void BindCoordinate(SimConstraintCoordinate coordinate, CoordinateKind kind, int slot)
    {
        if (!CoordinateBindings.TryGet(kind, out var bind)) throw new ArgumentException("Unsupported transmission coordinate.");
        bind(this, coordinate, slot);
    }

    private void ReadTransmissions(Span<byte> span, PhysicsWorldLayout layout)
    {
        _transmissions.Clear();
        OpenWorkWindow();
        for (var index = 0; index < layout.MechanicalTransmissions; index++)
        {
            while (_couplingPool.Count <= index) _couplingPool.Add(new());
            var transmission = _couplingPool[index];
            var offset = layout.MechanicalTransmissionOffset(index);
            var drivingSlot = checked((int)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionDrivingOffset));
            var drivenSlot = checked((int)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionDrivenOffset));
            transmission.Offset = offset;
            BindCoordinate(transmission.Driving, (CoordinateKind)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionDrivingKindOffset), drivingSlot);
            BindCoordinate(transmission.Driven, (CoordinateKind)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionDrivenKindOffset), drivenSlot);
            transmission.ConstraintKind = (TransmissionConstraintKind)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionKindOffset);
            transmission.Ratio = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionRatioOffset);
            transmission.Impulse = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionImpulseOffset);
            transmission.Work = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionWorkOffset);
            transmission.PositiveWork = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionPositiveWorkOffset);
            LoadRetention(span, transmission);
            LoadWorkWindow(span, transmission);
            _transmissions.Add(transmission);
            transmission.Engaged = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionCloseSecondsOffset) == 0f
                ? transmission.Retention?.Mode != RetentionMode.Releasing
                : (TransmissionEngagementPhase)ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionPhaseOffset) == TransmissionEngagementPhase.Engaged;
            if (!transmission.Engaged) transmission.Impulse = 0f;
        }
    }

    private static void AdvanceTransmissionClosures(Span<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs,
        ulong previousOrdinal, ulong currentOrdinal)
    {
        for (var index = 0; index < layout.MechanicalTransmissions; index++)
        {
            var offset = layout.MechanicalTransmissionOffset(index);
            var closeSeconds = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionCloseSecondsOffset);
            if (closeSeconds == 0f) continue;
            var supplied = inputs.TransmissionClosed[index];
            var closure = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionClosureOffset);
            if (supplied != (ReadU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionSuppliedOffset) == 1))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + PhysicsGpuAbi.MechanicalTransmissionOriginOrdinalOffset)..], previousOrdinal);
                WriteF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionOriginClosureOffset, closure);
            }
            var origin = BinaryPrimitives.ReadUInt64LittleEndian(span[(offset + PhysicsGpuAbi.MechanicalTransmissionOriginOrdinalOffset)..]);
            var initial = ReadF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionOriginClosureOffset);
            var elapsed = new CuriousContraptions.Abstractions.PhysicalTime(currentOrdinal).SecondsSince(new CuriousContraptions.Abstractions.PhysicalTime(origin));
            var travel = MathF.Min(elapsed, closeSeconds) / closeSeconds;
            closure = Math.Clamp(initial + (supplied ? travel : -travel), 0f, 1f);
            var phase = supplied
                ? (closure == 1f ? TransmissionEngagementPhase.Engaged : TransmissionEngagementPhase.Closing)
                : (closure == 0f ? TransmissionEngagementPhase.Open : TransmissionEngagementPhase.Opening);
            WriteU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionSuppliedOffset, supplied ? 1u : 0u);
            WriteF32(span, offset + PhysicsGpuAbi.MechanicalTransmissionClosureOffset, closure == 0f ? 0f : closure);
            WriteU32(span, offset + PhysicsGpuAbi.MechanicalTransmissionPhaseOffset, (uint)phase);
        }
    }

    private void CommitResidence(Span<byte> span, PhysicsWorldLayout layout, PhysicsInteractionSnapshot committedInteractions, ImmutableDictionary<CapturePairKey, CapturePairState>.Builder captureStates, uint sourceOrdinal, uint nextOrdinal)
    {
        var totalCaptured = 0u;
        for (var i = 0; i < layout.Sensors; i++)
        {
            var sensorOffset = layout.SensorOffset(i);
            var frameSlot = (int)ReadU32(span, sensorOffset + PhysicsGpuAbi.SensorFrameOffset);
            var named = ReadU32(span, sensorOffset + PhysicsGpuAbi.SensorTargetOffset);
            var rawKind = ReadU32(span, sensorOffset + PhysicsGpuAbi.SensorTargetKindOffset);
            var sensorId = new GpuSensorId(BinaryPrimitives.ReadUInt64LittleEndian(span[(sensorOffset + PhysicsGpuAbi.RecordIdentityOffset)..]));
            var participation = (SensorParticipation)ReadU32(span, sensorOffset + PhysicsGpuAbi.SensorParticipationOffset);
            var minimum = ReadVector(span, sensorOffset + PhysicsGpuAbi.SensorMinimumOffset);
            var maximum = ReadVector(span, sensorOffset + PhysicsGpuAbi.SensorMaximumOffset);
            var speedLimit = ReadF32(span, sensorOffset + PhysicsGpuAbi.SensorSpeedLimitOffset);
            var dwell = new DurationSeconds(ReadF32(span, sensorOffset + PhysicsGpuAbi.SensorDwellOffset));

            var frameBody = _allBodies[frameSlot];
            var (sensorPos, sensorRot) = ReadPose(span, sensorOffset + PhysicsGpuAbi.SensorPoseOffset);
            var worldRot = Quaternion.Normalize(Quaternion.Multiply(frameBody.Rotation, sensorRot));
            var worldPos = frameBody.Position + WorkshopCollisionKernels.RotateVector(frameBody.Rotation, sensorPos);
            foreach (var targetBody in _dynamicBodies)
            {
                if (!IPhysicsSceneDeclaration.CaptureParticipationAdmitted(participation, targetBody.HasParticipatingMaterial) ||
                    !PhysicsGpuAbi.MatchesTarget(span, in layout, rawKind, named, (uint)targetBody.BodySlot)) continue;
                var targetId = new GpuBodyId((ulong)targetBody.BodyIdHigh << 32 | targetBody.BodyIdLow);
                var key = new CapturePairKey(sensorId, targetId);
                var (previous, previousCaptureState) = committedInteractions.Capture(key);
                var phase = ResidencePhase.Outside;
                var startOrdinal = 0u;
                var startPhase = 0f;
                var occurrenceCount = 0u;
                var eventOrdinal = 0u;
                var loc = WorkshopCollisionKernels.InvRotateVector(worldRot, targetBody.Position - worldPos);
                var inside = loc.X >= minimum.X && loc.X <= maximum.X &&
                             loc.Y >= minimum.Y && loc.Y <= maximum.Y &&
                             loc.Z >= minimum.Z && loc.Z <= maximum.Z &&
                             targetBody.LinearVelocity.Length() <= speedLimit;

                if (previous.Phase == ResidencePhase.Qualified)
                {
                    phase = ResidencePhase.Qualified;
                    startOrdinal = previous.StartOrdinal;
                    startPhase = previous.StartPhase;
                }
                else if (inside)
                {
                    phase = ResidencePhase.Dwelling;
                    if (previous.Phase == ResidencePhase.Outside)
                        startOrdinal = sourceOrdinal;
                    else
                    {
                        startOrdinal = previous.StartOrdinal;
                        startPhase = previous.StartPhase;
                        if (ResidenceRead.ReachesDwell(new(startOrdinal, startPhase), new(nextOrdinal), dwell))
                        {
                            phase = ResidencePhase.Qualified;
                            occurrenceCount = 1;
                            eventOrdinal = nextOrdinal;
                        }
                    }
                }

                var residence = new ResidenceRead(sensorId, targetId, phase, occurrenceCount, startOrdinal, startPhase, eventOrdinal, 0f);
                var captureState = previousCaptureState.Consume(residence);
                if (phase == ResidencePhase.Outside && captureState.Phase == CaptureLatchPhase.Clear) captureStates.Remove(key);
                else captureStates[key] = new(residence, captureState);
                totalCaptured = checked(totalCaptured + occurrenceCount);
            }
        }

        WriteU32(span, PhysicsGpuAbi.HeaderCapturedCountOffset, totalCaptured);
    }

    /// <summary>The tick's substeps in the step scheduler's one order (Physics Core §4): per substep the gas and chamber state, the
    /// accepted-work windows' close and reopen, the row substep (<see cref="AdvanceRowSubstep"/>: L2S, L3, L4, the passes, L7 and L8),
    /// then the substep's observations.</summary>
    private void AdvanceSubsteps(Span<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs, int steps, uint sourceOrdinal, Span<ContactLoadSensorDeclaration> loadDeclarations, Span<int> loadFrames, Span<float> loadMass, ImmutableDictionary<WorkPairKey, ContactWorkOccurrence>.Builder workStates)
    {
        var dt = WorkshopConstraintSolver.SubstepSeconds;
        var loadRows = loadDeclarations.Length;
        var motionOffset = layout.MotionOffset;
        BeginRowTick(span, layout, inputs, steps, sourceOrdinal, workStates);
        for (var s = 0; s < steps; s++)
        {
            _rowTickSubstep = s;
            AdvanceGas(span, layout, dt);
            // D5's substep sync point: after the tick's decode and the gas step (the geometry changes before the row substep), before
            // every query of the substep's head (chamber phases, the finite-work admission's exit clearance, guides, compliant force
            // and airflow candidates).
            Spatial.Sync();
            foreach (var transmission in _transmissions)
            {
                transmission.StepWork = 0f;
                transmission.StepPositive = 0f;
                transmission.Retention?.BeginSubstep();
            }
            SampleDepartures(span, layout, dt);
            EvaluateChambers(span, in layout);
            CloseWorkWindow();
            OpenWorkWindow();
            AdvanceRowSubstep(span);
            foreach (var transmission in _transmissions) transmission.Retention?.SampleRelaxedRate();
            CommitConstraints(span, dt);
            CommitCoordinateTravel(span, layout, dt, sourceOrdinal + (uint)s + 1);
            // Loads are read after the restitution pass: a point that carried normal impulse presses its face even from the gap.
            if (loadRows > 0) MeasureContactLoads(loadDeclarations[..loadRows], loadFrames[..loadRows], loadMass[..loadRows]);
            // Each sample's contact state and the bed's deflection follow this substep's resulting pose; the next substep's force reads them.
            UpdateCompliantContacts(span, layout);

            CommitIntegrity(span, layout, sourceOrdinal + (uint)s + 1);
            CommitContactObservations(span, layout, sourceOrdinal, s);
            foreach (var transmission in _transmissions) CommitTransmission(span, transmission);
            CommitMotion(span, motionOffset, steps, s, sourceOrdinal);
        }
        RowDiagnostics.EndTick();
    }


    /// <summary>Each guide's centring acceleration on the dynamic bodies it holds (D10): per guide, the bodies with a collider in its
    /// world box grown by the origin reach R the last sync took (<see cref="SpatialIndex.OriginReach"/>) and the slop, then the guide
    /// test per candidate, each candidate body a visit of the guide user; each body takes its nearest guide's acceleration, ties broken
    /// by owner and then guide identity.</summary>
    private void ApplyGuides(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, float dt)
    {
        var guideCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderGuideCountOffset, 4));
        if (guideCount == 0) return;
        var reach = new Vector3(Spatial.OriginReach + SpatialIndex.Slop);
        _guidedBodies.Clear();
        for (var g = 0; g < guideCount; g++)
        {
            var guideOffset = layout.GuideOffset(g);
            var maxAcc = ReadF32(span, guideOffset + PhysicsGpuAbi.GuideMaximumAccelerationOffset);
            if (maxAcc <= 0f) continue;
            var frameSlot = (int)ReadU32(span, guideOffset + PhysicsGpuAbi.GuideFrameOffset);
            var named = ReadU32(span, guideOffset + PhysicsGpuAbi.GuideTargetOffset);
            var rawKind = ReadU32(span, guideOffset + PhysicsGpuAbi.GuideTargetKindOffset);
            var minimum = ReadVector(span, guideOffset + PhysicsGpuAbi.GuideMinimumOffset);
            var maximum = ReadVector(span, guideOffset + PhysicsGpuAbi.GuideMaximumOffset);
            var supportHeight = ReadF32(span, guideOffset + PhysicsGpuAbi.GuideSupportHeightOffset);
            var supportMargin = ReadF32(span, guideOffset + PhysicsGpuAbi.GuideSupportMarginOffset);
            var frameBody = _allBodies[frameSlot];
            var (guidePos, guideRot) = ReadPose(span, guideOffset + PhysicsGpuAbi.GuidePoseOffset);
            var worldRot = Quaternion.Normalize(Quaternion.Multiply(frameBody.Rotation, guideRot));
            var worldPos = frameBody.Position + WorkshopCollisionKernels.RotateVector(frameBody.Rotation, guidePos);
            var up = WorkshopCollisionKernels.RotateVector(worldRot, Vector3.UnitY);
            var owner = (ulong)frameBody.BodyIdHigh << 32 | frameBody.BodyIdLow;
            var guide = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(guideOffset + PhysicsGpuAbi.RecordIdentityOffset, 8));

            var centre = worldPos + WorkshopCollisionKernels.RotateVector(worldRot, (minimum + maximum) * 0.5f);
            var half = (maximum - minimum) * 0.5f;
            var extent = Vector3.Abs(WorkshopCollisionKernels.RotateVector(worldRot, Vector3.UnitX)) * half.X +
                Vector3.Abs(up) * half.Y + Vector3.Abs(WorkshopCollisionKernels.RotateVector(worldRot, Vector3.UnitZ)) * half.Z;
            _surfaceBodies.Clear();
            CollectBodies(centre - extent - reach, centre + extent + reach, QueryUser.Guides, _surfaceBodies);
            Spatial.Diagnostics.RecordVisits(QueryUser.Guides, _surfaceBodies.Items.Count);
            foreach (var d in _surfaceBodies.Items)
            {
                var targetBody = _dynamicBodies[d];
                if (!targetBody.HasParticipatingMaterial ||
                    !PhysicsGpuAbi.MatchesTarget(span, in layout, rawKind, named, (uint)targetBody.BodySlot)) continue;
                var lowest = float.PositiveInfinity;
                foreach (var slot in Spatial.BodyColliders(targetBody.BodySlot))
                {
                    var child = Spatial.Collider(slot)!;
                    if (child.Participation == CollisionParticipation.Disabled) continue;
                    lowest = MathF.Min(lowest, Vector3.Dot(WorkshopCollisionKernels.SupportPoint(child, -up) - worldPos, up));
                }
                var loc = WorkshopCollisionKernels.InvRotateVector(worldRot, targetBody.Position - worldPos);
                var locV = WorkshopCollisionKernels.InvRotateVector(worldRot, targetBody.LinearVelocity);
                var inside = loc.X >= minimum.X && loc.X <= maximum.X &&
                             loc.Y >= minimum.Y && loc.Y <= maximum.Y &&
                             loc.Z >= minimum.Z && loc.Z <= maximum.Z &&
                             lowest >= supportHeight - supportMargin &&
                             locV.Y <= 0f;
                if (!inside) continue;
                var flatLen = MathF.Sqrt(loc.X * loc.X + loc.Z * loc.Z);
                var accScale = -maxAcc / MathF.Max(1.0f, flatLen);
                var aWorld = WorkshopCollisionKernels.RotateVector(worldRot, new Vector3(loc.X * accScale, 0f, loc.Z * accScale));
                var choice = new GuideChoice(loc.X * loc.X + loc.Z * loc.Z, owner, guide, aWorld);
                if (!_guidedBodies.TryGetValue(d, out var best) || choice.Precedes(best)) _guidedBodies[d] = choice;
            }
        }
        foreach (var (d, choice) in _guidedBodies)
        {
            var targetBody = _dynamicBodies[d];
            targetBody.Vx += choice.Acceleration.X * dt;
            targetBody.Vy += choice.Acceleration.Y * dt;
            targetBody.Vz += choice.Acceleration.Z * dt;
        }
    }

    /// <summary>A guide's claim on one body: its squared in-plane distance, owner and guide identities and acceleration.</summary>
    private readonly record struct GuideChoice(float Distance, ulong Owner, ulong Guide, Vector3 Acceleration)
    {
        /// <summary>The nearer guide wins; a tie goes to the lower owner and then the lower guide identity.</summary>
        public bool Precedes(GuideChoice other) => Distance < other.Distance ||
            (Distance == other.Distance && (Owner < other.Owner || (Owner == other.Owner && Guide < other.Guide)));
    }

    private readonly Dictionary<int, GuideChoice> _guidedBodies = [];

    /// <summary>L3's narrowphase over the substep's candidate pairs: the contact points of every pair, internal features removed and
    /// rigid supports grouped, in each row substep's prologue (<see cref="PrepareRowSubstep"/>).</summary>
    private void GenerateContacts(float dt)
    {
        _contacts.Clear();
        _manifolds.Clear();
        foreach (var pair in _candidatePairs)
        {
            var colA = pair.ColA;
            var colB = pair.ColB;
            if (colA.Index > colB.Index) (colA, colB) = (colB, colA);

            // The candidate reach is the tick's envelope; the contact margin uses the pair's actual motion.
            var bA = colA.Body;
            var bB = colB.Body;
            var relSpeed = (bA.LinearVelocity - bB.LinearVelocity).Length() +
                bA.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(colA) +
                bB.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(colB);

            var first = _contacts.Count;
            var margin = WorkshopConstraintSolver.NarrowphaseMargin + relSpeed * dt;
            WorkshopCollisionKernels.GenerateManifold(colA, colB, margin, _contacts);
            WorkshopCollisionKernels.AdvanceSpeculativeSphereContact(colA, colB, margin, dt, _contacts, first, _probeCollider, _probeContacts);
            AddOwnedManifolds(first);
        }

        WorkshopCollisionKernels.RemoveInternalFeatures(_manifolds, _contacts);
        WorkshopCollisionKernels.GroupRigidSupports(_manifolds, _contacts, _manifoldPool);
    }

    private void IntegrateBodies(float dt)
    {
        foreach (var b in _dynamicBodies)
        {
            // A sleeping body (L5's sleep rule) is not integrated: its committed pose stays exactly where it fell asleep.
            if (b.Asleep) { b.MotionV = b.MotionW = Vector3.Zero; continue; }
            WorkshopConstraintSolver.ClampVelocity(b);
            b.MotionV = b.LinearVelocity; b.MotionW = b.AngularVelocity;
            var prevCellX = b.CellX; var prevCellY = b.CellY; var prevCellZ = b.CellZ;
            var prevLocX = b.LocalX; var prevLocY = b.LocalY; var prevLocZ = b.LocalZ;
            var prevQ = b.Rotation;
            var prevRelativeRotation = b.TickRelativeRotation;

            // The body turns by its midpoint spin ω + ½h·ω̇ (Physics Core §5.4), which the momentum carry after the solve reads.
            var turn = GyroscopicStep.Turn(b.AngularVelocity, Quaternion.Multiply(prevQ, b.Principal), b.InvI, dt);
            var wLen = turn.Length();
            var halfAngle = wLen * dt * 0.5f;
            // The analytic sin(w dt/2)/w limit also handles underflow in the length calculation.
            var sAngle = wLen == 0f ? dt * 0.5f : MathF.Sin(halfAngle) / wLen;
            var dq = new Quaternion(turn.X * sAngle, turn.Y * sAngle, turn.Z * sAngle, MathF.Cos(halfAngle));
            b.TickRelativeRotation = Quaternion.Normalize(Quaternion.Multiply(dq, b.TickRelativeRotation));
            var nq = Quaternion.Normalize(Quaternion.Multiply(b.TickRelativeRotation, b.TickStartRotation));

            var cm = b.CentreOfMass + b.LinearVelocity * dt;
            var offset = Vector3.Transform(b.ComLocal, nq);
            var nPos = cm - offset;

            b.LocalX += (nPos.X - b.Px) * 16.0f;
            b.LocalY += (nPos.Y - b.Py) * 16.0f;
            b.LocalZ += (nPos.Z - b.Pz) * 16.0f;
            b.Qx = nq.X; b.Qy = nq.Y; b.Qz = nq.Z; b.Qw = nq.W;

            var carryX = (int)MathF.Floor(b.LocalX + 0.5f);
            var carryY = (int)MathF.Floor(b.LocalY + 0.5f);
            var carryZ = (int)MathF.Floor(b.LocalZ + 0.5f);
            b.CellX += carryX; b.LocalX -= carryX;
            b.CellY += carryY; b.LocalY -= carryY;
            b.CellZ += carryZ; b.LocalZ -= carryZ;

            b.Px = (b.CellX + b.LocalX) / 16.0f;
            b.Py = (b.CellY + b.LocalY) / 16.0f;
            b.Pz = (b.CellZ + b.LocalZ) / 16.0f;

            if (!float.IsFinite(b.Px + b.Py + b.Pz + b.Qx + b.Qy + b.Qz + b.Qw + b.Vx + b.Vy + b.Vz + b.Wx + b.Wy + b.Wz))
            {
                b.CellX = prevCellX; b.CellY = prevCellY; b.CellZ = prevCellZ;
                b.LocalX = prevLocX; b.LocalY = prevLocY; b.LocalZ = prevLocZ;
                b.Px = (b.CellX + b.LocalX) / 16.0f;
                b.Py = (b.CellY + b.LocalY) / 16.0f;
                b.Pz = (b.CellZ + b.LocalZ) / 16.0f;
                b.Qx = prevQ.X; b.Qy = prevQ.Y; b.Qz = prevQ.Z; b.Qw = prevQ.W;
                b.TickRelativeRotation = prevRelativeRotation;
                b.Vx = b.Vy = b.Vz = b.Wx = b.Wy = b.Wz = 0f;
            }
            WorkshopCollisionKernels.UpdateDynamicFrame(b);
        }

    }

    /// <summary>A taut span route's committed travel (its length at or beyond its maximum at the substep's committed pose): its ends'
    /// committed speeds along the route's end directions, averaged over its dynamic ends, times the substep.</summary>
    private static void AdvanceSpanTravel(SimTensileRoute route, float dt)
    {
        if (!route.Complete || route.Cut) return;
        var aPoint = route.A.Position + Vector3.Transform(route.LocalA, route.A.Rotation);
        var bPoint = route.B.Position + Vector3.Transform(route.LocalB, route.B.Rotation);
        var guides = route.Geometry.PrepareGuides(route.Guides.Count);
        for (var i = 0; i < route.Guides.Count; i++)
            guides[i] = new(route.Guides[i].Body.Position, route.Guides[i].Body.Rotation, route.Guides[i].Radius, route.Guides[i].Offset);
        var evaluated = RopeGeometry.EvaluateRoute(aPoint, bPoint, guides, route.Geometry);
        var length = evaluated.TotalLength;
        if (!(length >= route.Maximum) || !(length > 1e-6f) || !float.IsFinite(length)) return;
        var vA = route.A.LinearVelocity + Vector3.Cross(route.A.AngularVelocity, aPoint - route.A.CentreOfMass);
        var vB = route.B.LinearVelocity + Vector3.Cross(route.B.AngularVelocity, bPoint - route.B.CentreOfMass);
        var termA = Vector3.Dot(evaluated.UnitA, vA);
        var termB = -Vector3.Dot(evaluated.UnitB, vB);
        var dynamicA = route.A.Motion == RigidMotionKind.Dynamic;
        var dynamicB = route.B.Motion == RigidMotionKind.Dynamic;
        var rate = dynamicA && dynamicB ? (termA + termB) * 0.5f : dynamicA ? termA : termB;
        route.Travel += rate * dt;
    }

    private void CommitConstraints(Span<byte> span, float dt)
    {

        foreach (var tensile in _tensile)
        {
            AdvanceSpanTravel(tensile, dt);
            foreach (var offset in tensile.Offsets)
            {
                WriteF32(span, offset + PhysicsGpuAbi.TensileImpulseOffset, tensile.Impulse);
                WriteF32(span, offset + PhysicsGpuAbi.TensileTravelOffset, tensile.Travel);
            }
        }
        foreach (var joint in _joints)
        {
            // The drive's work and tick work were added from its row's L8 charge (WriteRowImpulses).
            for (var row = 0; row < PhysicsGpuAbi.PrismaticRowCount; row++)
                WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticImpulseOffset + row * 4, joint.Impulses[row]);
            Rows.ServoCommands.Observe(joint, _contacts);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticMotorImpulseOffset, joint.MotorImpulse);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticCommandSpeedOffset, joint.CommandSpeed);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticHoldCoordinateOffset, joint.HoldCoordinate);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticWorkOffset, joint.Work);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticTickWorkOffset, joint.TickWork);
            WriteU32(span, joint.Offset + PhysicsGpuAbi.PrismaticHoldingOffset, joint.Holding ? 1u : 0u);
            WriteU32(span, joint.Offset + PhysicsGpuAbi.PrismaticPhaseOffset, (uint)joint.Phase);
            WriteU32(span, joint.Offset + PhysicsGpuAbi.PrismaticArrivalOffset, (uint)joint.Arrival);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.PrismaticArrivalTargetOffset, joint.ArrivalTarget);
            // The committed moving-contact lane: a positive normal impulse on the moving body from anything but its base.
            foreach (var c in _contacts)
                if (c.LambdaN > 0f && ((c.A == joint.B && c.B != joint.A) || (c.B == joint.B && c.A != joint.A)))
                {
                    joint.MovingContact = true;
                    break;
                }
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(joint.Offset + PhysicsGpuAbi.PrismaticMovingContactOffset, 4),
                joint.MovingContact ? 1u : 0u);
        }
        foreach (var joint in _revoluteJoints)
        {
            // With this substep's committed velocities the relative axial spin ω_rel advances the signed travel by ω_rel·h; the drive's
            // work was added from its row's L8 charge (WriteRowImpulses).
            joint.TravelAngle += RevoluteRate(joint) * dt;
            for (var row = 0; row < PhysicsGpuAbi.RevoluteRowCount; row++)
                WriteF32(span, joint.Offset + PhysicsGpuAbi.RevoluteImpulseOffset + row * 4, joint.Impulses[row]);
            WriteU32(span, joint.Offset + PhysicsGpuAbi.RevoluteSuppliedOffset, joint.SupplyClosed ? 1u : 0u);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.RevoluteTravelOffset, joint.TravelAngle);
            WriteF32(span, joint.Offset + PhysicsGpuAbi.RevoluteWorkOffset, joint.Work);
        }

    }

    private void CommitContactObservations(Span<byte> span, PhysicsWorldLayout layout, uint sourceOrdinal, int s)
    {
        // A point that carried normal impulse this substep, touching or speculative, is a contact (Box2D v3 hit events).
        foreach (var c in _contacts)
        {
            if (c.MaxImpulse <= 0f) continue;
            if (c.A.Motion == RigidMotionKind.Dynamic && c.B.Motion == RigidMotionKind.Static) EmitContactEvents(span, layout, c.ColB, c.A, -c.RelVel, s, sourceOrdinal);
            else if (c.B.Motion == RigidMotionKind.Dynamic && c.A.Motion == RigidMotionKind.Static) EmitContactEvents(span, layout, c.ColA, c.B, -c.RelVel, s, sourceOrdinal);
        }

        var orientationCount = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(PhysicsGpuAbi.HeaderOrientationSensorCountOffset, 4));
        for (var o = 0; o < orientationCount; o++)
        {
            var oOffset = layout.OrientationSensorOffset(o);
            if (ReadU32(span, oOffset + PhysicsGpuAbi.OrientationSensorPhaseOffset) != (uint)OrientationSensorPhase.Armed) continue;
            var sensedSlot = (int)ReadU32(span, oOffset + PhysicsGpuAbi.OrientationSensorBodyOffset);
            if (!_allBodies.TryGetValue(sensedSlot, out var sensed)) continue;

            var declaredXyz = ReadVector(span, oOffset + PhysicsGpuAbi.OrientationSensorRotationOffset);
            var qDeclared = new Quaternion(declaredXyz,
                ReadF32(span, oOffset + PhysicsGpuAbi.OrientationSensorRotationOffset + PhysicsGpuAbi.VectorBytes));

            var alignment = MathF.Abs(sensed.Qx * qDeclared.X + sensed.Qy * qDeclared.Y + sensed.Qz * qDeclared.Z + sensed.Qw * qDeclared.W);
            if (alignment <= ReadF32(span, oOffset + PhysicsGpuAbi.OrientationSensorCosineOffset))
            {
                WriteU32(span, oOffset + PhysicsGpuAbi.OrientationSensorPhaseOffset, (uint)OrientationSensorPhase.Fired);
                WriteU32(span, oOffset + PhysicsGpuAbi.OrientationSensorOrdinalOffset, sourceOrdinal + (uint)s + 1);
                WriteF32(span, oOffset + PhysicsGpuAbi.OrientationSensorEventPhaseOffset, 0f);
            }
        }

    }

    private void CommitMotion(Span<byte> span, int motionOffset, int steps, int s, uint sourceOrdinal)
    {
        foreach (var b in _dynamicBodies)
        {
            var pieceOffset = motionOffset + PhysicsMotionRead.HeaderBytes + (b.DynamicIndex * steps + s) * PhysicsMotionRead.PieceBytes;
            span.Slice(pieceOffset, PhysicsMotionRead.PieceBytes).Clear();
            var pieceSpan = span.Slice(pieceOffset, PhysicsMotionRead.PieceBytes);

            // The piece describes the interval just integrated, starting at its recorded pre-integration pose.
            // The sole motion record interpolates actual integrated velocities, never a later relaxed state.
            WriteU32(pieceSpan, PhysicsMotionRead.StartOrdinalOffset, sourceOrdinal + (uint)s);
            WriteU32(pieceSpan, PhysicsMotionRead.EndOrdinalOffset, sourceOrdinal + (uint)s + 1);
            WriteU32(pieceSpan, PhysicsMotionRead.OwnerOffset, b.BodyIdLow);
            WriteU32(pieceSpan, PhysicsMotionRead.OwnerOffset + sizeof(uint), b.BodyIdHigh);
            var centre = b.Cm0 * 16f;
            var cellX = (int)MathF.Floor(centre.X + .5f);
            var cellY = (int)MathF.Floor(centre.Y + .5f);
            var cellZ = (int)MathF.Floor(centre.Z + .5f);
            BinaryPrimitives.WriteInt32LittleEndian(pieceSpan.Slice(PhysicsMotionRead.CellOffset, 4), cellX);
            BinaryPrimitives.WriteInt32LittleEndian(pieceSpan.Slice(PhysicsMotionRead.CellOffset + sizeof(int), 4), cellY);
            BinaryPrimitives.WriteInt32LittleEndian(pieceSpan.Slice(PhysicsMotionRead.CellOffset + 2 * sizeof(int), 4), cellZ);
            WriteVector(pieceSpan, PhysicsMotionRead.CentreRemainderOffset, centre.X - cellX, centre.Y - cellY, centre.Z - cellZ);
            WriteVector(pieceSpan, PhysicsMotionRead.RotationOffset, b.Q0.X, b.Q0.Y, b.Q0.Z);
            WriteF32(pieceSpan, PhysicsMotionRead.RotationOffset + PhysicsGpuAbi.VectorBytes, b.Q0.W);
            WriteVector(pieceSpan, PhysicsMotionRead.VelocityOffset, b.MotionV);
            WriteVector(pieceSpan, PhysicsMotionRead.AngularVelocityOffset, b.MotionW);
        }
    }

    /// <summary>Every declared compliant surface (Story 10.5, CAT-065 §2) as a massless unilateral spring-damper bed on its static frame,
    /// applied once per substep as an external force beside gravity. The bed meets each dynamic body at its four support samples
    /// (<see cref="SampleMembrane"/>), each with its own committed contact state and offset (<see cref="UpdateCompliantContacts"/>). A
    /// sample bears the bed when it is <see cref="CompliantSampleState.OnTop"/>, over the bed (<see cref="OverBed"/>) and below the rest
    /// plane, a purely geometric condition read from the substep's starting pose, and then carries a quarter of the bed:
    /// Fᵢ = max(0, (k/4)·(dᵢ − oᵢ) − (c/4)·vᵢ) along n, with dᵢ = clamp(rest − heightᵢ, 0, stroke), oᵢ the sample's committed offset
    /// (the depth the bed was not paid for), vᵢ the normal velocity there and c = 2ζ√(k·m). Outside and Under samples get nothing; the
    /// frame carries them. The bed never pulls, and its spring part is the gradient of Σ½(k/4)·(dᵢ − oᵢ)², so it returns only compression
    /// it took while bearing that sample. All four samples are read before any is applied. Only the bodies in the surface's footprint
    /// prism (<see cref="CompliantCandidates"/>) can have a sample over the bed, so only they are read.</summary>
    private void ApplyCompliantMembranes(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, float dt)
    {
        for (var s = 0; s < layout.CompliantSurfaces; s++)
        {
            var membrane = ReadMembrane(span, layout, s);
            var sampleTension = membrane.Tension / MembraneSamples;
            CompliantCandidates(membrane, _surfaceBodies);
            foreach (var d in _surfaceBodies.Items)
            {
                var body = _dynamicBodies[d];
                var row = layout.CompliantEngagementOffset(s, body.DynamicIndex);
                var onTop = false;
                for (var i = 0; i < MembraneSamples; i++) onTop |= SampleState(span, row, i) == CompliantSampleState.OnTop;
                if (!onTop || !SampleMembrane(membrane, body)) continue;
                var sampleDamping = 2f * membrane.DampingRatio * MathF.Sqrt(membrane.Tension * body.Mass) / MembraneSamples;
                for (var i = 0; i < MembraneSamples; i++)
                {
                    _membraneImpulses[i] = 0f;
                    var support = _membraneSamples[i];
                    var local = support - membrane.Origin;
                    var depth = Depth(membrane, Vector3.Dot(local, membrane.Normal));
                    if (SampleState(span, row, i) != CompliantSampleState.OnTop || depth <= 0f || !OverBed(membrane, local)) continue;
                    var offset = ReadF32(span, row + PhysicsGpuAbi.CompliantSampleOffsetOffset + 4 * i);
                    var angular = Vector3.Cross(support - body.CentreOfMass, membrane.Normal);
                    var velocity = ConstraintBodyImpulse.ConstraintVelocity(body, membrane.Normal, angular);
                    _membraneImpulses[i] = MathF.Max(0f, sampleTension * (depth - offset) - sampleDamping * velocity) * dt;
                    _membraneAxes[i] = angular;
                }
                for (var i = 0; i < MembraneSamples; i++)
                    if (_membraneImpulses[i] > 0f) new ImpulseJacobian(body, membrane.Normal, _membraneAxes[i]).ApplyContact(_membraneImpulses[i]);
            }
        }
    }

    /// <summary>Each support sample's committed contact state and offset on each compliant surface, from the substep's resulting pose
    /// (CAT-065 §2), and each surface's committed deflection; the next substep's membrane force reads them at that same pose. One uniform
    /// rule per (surface, dynamic body, sample direction i), with overᵢ (<see cref="OverBed"/>) and dᵢ = clamp(rest − heightᵢ, 0, stroke):
    /// <list type="bullet">
    /// <item>not overᵢ: Outside, oᵢ = 0;</item>
    /// <item>Outside and overᵢ: OnTop with oᵢ = dᵢ when its unclamped depth max(0, rest − heightᵢ) is at most the surface's declared
    /// arrival depth a, otherwise Under, oᵢ = 0 (classifying on the unclamped depth keeps a deep entry Under whatever the stroke);</item>
    /// <item>Under and overᵢ: OnTop with oᵢ = 0 once dᵢ = 0 (it rose to the plane), otherwise Under;</item>
    /// <item>OnTop and overᵢ: OnTop, oᵢ = min(oᵢ, dᵢ).</item>
    /// </list>
    /// It keeps three invariants: (1) a sample that reaches the footprint on top (from above the plane, or crossing its edge no deeper than
    /// the arrival depth) bears the bed while it stays over it; (2) a sample that enters the footprint deeper than the arrival depth is
    /// never pushed until it rises to the plane; (3) the bed never returns more energy than it took, because a sample starts bearing with
    /// its offset at its entry depth and the offset only shrinks; the one exception is a support-direction jump between body features
    /// (at most about ε × the body's width), which can carry a sample's offset to a deeper point and so store up to that much unpaid
    /// compression. The deflection is the deepest dᵢ among OnTop over-bed samples, zero
    /// when there is none. Zeroed rows (Run and Reset) are Outside and classify themselves on the first update. The rule visits the
    /// bodies in the footprint prism (<see cref="CompliantCandidates"/>) and the surface's engaged bodies; any other body has every sample
    /// not over the bed and an Outside row, which the rule leaves Outside.</summary>
    private void UpdateCompliantContacts(Span<byte> span, PhysicsWorldLayout layout)
    {
        for (var s = 0; s < layout.CompliantSurfaces; s++)
        {
            var membrane = ReadMembrane(span, layout, s);
            var deflection = 0f;
            var engaged = _engagedBodies[s];
            CompliantCandidates(membrane, _surfaceBodies);
            foreach (var d in engaged.Items) _surfaceBodies.Add(d);
            _nextEngaged.Clear();
            foreach (var d in _surfaceBodies.Items)
            {
                var body = _dynamicBodies[d];
                var row = layout.CompliantEngagementOffset(s, body.DynamicIndex);
                var sampled = SampleMembrane(membrane, body);
                var engagedNow = false;
                for (var i = 0; i < MembraneSamples; i++)
                {
                    var offsetAt = row + PhysicsGpuAbi.CompliantSampleOffsetOffset + 4 * i;
                    var (state, offset) = (CompliantSampleState.Outside, 0f);
                    var local = _membraneSamples[i] - membrane.Origin;
                    if (sampled && OverBed(membrane, local))
                    {
                        var height = Vector3.Dot(local, membrane.Normal);
                        var depth = Depth(membrane, height);
                        var below = MathF.Max(0f, membrane.Rest - height);
                        (CompliantSampleState State, float Offset) next = SampleState(span, row, i) switch
                        {
                            CompliantSampleState.Outside => below <= membrane.ArrivalDepth ? (CompliantSampleState.OnTop, depth) : (CompliantSampleState.Under, 0f),
                            CompliantSampleState.Under => depth > 0f ? (CompliantSampleState.Under, 0f) : (CompliantSampleState.OnTop, 0f),
                            CompliantSampleState.OnTop => (CompliantSampleState.OnTop, MathF.Min(ReadF32(span, offsetAt), depth)),
                            _ => throw new ArgumentException("Undefined compliant sample state.")
                        };
                        (state, offset) = next;
                        if (next.State == CompliantSampleState.OnTop) deflection = MathF.Max(deflection, depth);
                    }
                    engagedNow |= state != CompliantSampleState.Outside;
                    WriteU32(span, row + PhysicsGpuAbi.CompliantSampleStateOffset + 4 * i, (uint)state);
                    WriteF32(span, offsetAt, offset);
                }
                if (engagedNow) _nextEngaged.Add(d);
            }
            engaged.Clear();
            foreach (var d in _nextEngaged.Items) engaged.Add(d);
            WriteF32(span, layout.CompliantSurfaceOffset(s) + PhysicsGpuAbi.CompliantSurfaceDeflectionOffset, deflection);
        }
    }

    /// <summary>Sample <paramref name="i"/>'s committed contact state in the engagement row at <paramref name="row"/>.</summary>
    private static CompliantSampleState SampleState(ReadOnlySpan<byte> span, int row, int i) =>
        (CompliantSampleState)ReadU32(span, row + PhysicsGpuAbi.CompliantSampleStateOffset + 4 * i);

    /// <summary>A sample's depth below the rest plane at height <paramref name="height"/> along n, within the stroke.</summary>
    private static float Depth(in Membrane membrane, float height) => Math.Clamp(membrane.Rest - height, 0f, membrane.Stroke);

    /// <summary>Whether a sample, at <paramref name="local"/> from the surface origin, lies over the bed: within the half-extents plus
    /// the footprint edge (<see cref="FootprintEdge"/>) on both in-plane axes.</summary>
    private static bool OverBed(in Membrane membrane, Vector3 local) =>
        MathF.Abs(Vector3.Dot(local, membrane.Right)) <= membrane.HalfX + FootprintEdge &&
        MathF.Abs(Vector3.Dot(local, membrane.Forward)) <= membrane.HalfZ + FootprintEdge;

    /// <summary>One compliant surface in world space: its frame's position and rotated basis (normal n = R·Y), its declaration, and
    /// the four diagonal sample directions −n ± ε·right ± ε·forward.</summary>
    private readonly record struct Membrane(Vector3 Origin, Vector3 Normal, Vector3 Right, Vector3 Forward,
        float HalfX, float HalfZ, float Rest, float Stroke, float ArrivalDepth, float Tension, float DampingRatio);

    private Membrane ReadMembrane(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, int surface)
    {
        var offset = layout.CompliantSurfaceOffset(surface);
        var frame = _allBodies[(int)ReadU32(span, offset + PhysicsGpuAbi.CompliantSurfaceBodyOffset)];
        return new Membrane(frame.Position,
            WorkshopCollisionKernels.RotateVector(frame.Rotation, Vector3.UnitY),
            WorkshopCollisionKernels.RotateVector(frame.Rotation, Vector3.UnitX),
            WorkshopCollisionKernels.RotateVector(frame.Rotation, Vector3.UnitZ),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceHalfXOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceHalfZOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceRestHeightOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceMaxStrokeOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceArrivalDepthOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceTensionOffset),
            ReadF32(span, offset + PhysicsGpuAbi.CompliantSurfaceDampingRatioOffset));
    }

    /// <summary>The body's support points in the current membrane's four diagonal sample directions, into the sample scratch. The
    /// diagonals give an axis-aligned box all four bottom corners (a box resolves a zero direction component to +H), a flat face its
    /// extreme vertices or rim points and a sphere four points within r·ε√2 of its bottom, so a flat payload rests flat. False for a
    /// body with no collider.</summary>
    private bool SampleMembrane(in Membrane membrane, SimBody body)
    {
        for (var i = 0; i < MembraneSamples; i++)
        {
            var right = (i & 1) == 0 ? membrane.Right : -membrane.Right;
            var forward = (i & 2) == 0 ? membrane.Forward : -membrane.Forward;
            var direction = Vector3.Normalize(-membrane.Normal + MembraneSampleSpread * (right + forward));
            var reach = float.NegativeInfinity;
            foreach (var slot in Spatial.BodyColliders(body.BodySlot))
            {
                var child = Spatial.Collider(slot)!;
                if (child.Participation == CollisionParticipation.Disabled) continue;
                var point = WorkshopCollisionKernels.SupportPoint(child, direction);
                var along = Vector3.Dot(point, direction);
                if (along > reach) { reach = along; _membraneSamples[i] = point; }
            }
            if (reach == float.NegativeInfinity) return false;
        }
        return true;
    }

    /// <summary>The bed's support samples per body, and the tilt of each sample direction from −n along each in-plane axis (small, so
    /// a sphere's samples sit close to its bottom, while a flat face still yields its extreme vertices).</summary>
    private const int MembraneSamples = 4;
    private const float MembraneSampleSpread = 1f / 64f;
    /// <summary>The footprint edge e, 1 cm: a sample is over the bed within the half-extents plus e on both in-plane axes. It is a flush-
    /// contact tolerance, independent of any frame's dimensions: it covers a load pressed flush against a frame face, whose edge samples
    /// sit a fraction of a millimetre past the footprint (the contact slop). It is not widened, so a sample on a frame top beyond the
    /// footprint edge does not count as over the bed. The arrival depth, which a frame sizes, is declared per surface.</summary>
    private const float FootprintEdge = 1e-2f;
    private readonly Vector3[] _membraneSamples = new Vector3[MembraneSamples];
    private readonly Vector3[] _membraneAxes = new Vector3[MembraneSamples];
    private readonly float[] _membraneImpulses = new float[MembraneSamples];
}
