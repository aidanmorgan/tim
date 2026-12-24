using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>L8's sensor-volume stage (Sensors §3; Physics Core §4 step 8; ENGINE-SENSOR-VOLUMES D4–D7): at every substep endpoint, after
/// the contact observations, each residence sensor takes its candidates from the query service in its frame body's current pose, decides
/// occupancy by its declared rule and judges speed relative to the frame. The pair levels live in per-tick scratch seeded from the
/// committed snapshot; the snapshot is written once, at the end of the tick.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>A residence sensor row, decoded once a tick: identity, frame slot, target selector, participation, local pose and box,
    /// speed limit, dwell and occupancy rule.</summary>
    private readonly record struct ResidenceRow(GpuSensorId Id, int Frame, ContactRowTarget Target, SensorParticipation Participation,
        Vector3 Position, Quaternion Rotation, Vector3 Minimum, Vector3 Maximum, float SpeedLimit, DurationSeconds Dwell,
        ResidenceOccupancy Occupancy);

    private ResidenceRow[] _residenceRows = [];
    /// <summary>The tick's pair levels: the committed pairs with this tick's occurrence cleared, then every pair a substep occupies.</summary>
    private readonly Dictionary<CapturePairKey, ResidenceRead> _residencePairs = [];
    private readonly HashSet<CapturePairKey> _occupiedPairs = [];
    private readonly List<CapturePairKey> _vacatedPairs = [];
    private readonly BodySet _residenceBodies = new();
    private readonly QueryResults<RegionHit> _residenceHits = new();
    private readonly HollowPartner[] _residenceRegion = new HollowPartner[1];

    /// <summary>The tick's residence decode: each sensor row once, and the committed pair levels as the tick's starting scratch.</summary>
    private void BeginResidence(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, PhysicsInteractionSnapshot committed)
    {
        if (_residenceRows.Length != layout.Sensors) _residenceRows = new ResidenceRow[layout.Sensors];
        for (var i = 0; i < layout.Sensors; i++)
        {
            var offset = layout.SensorOffset(i);
            var (position, rotation) = ReadPose(span, offset + PhysicsGpuAbi.SensorPoseOffset);
            _residenceRows[i] = new(new(BinaryPrimitives.ReadUInt64LittleEndian(span[(offset + PhysicsGpuAbi.RecordIdentityOffset)..])),
                (int)ReadU32(span, offset + PhysicsGpuAbi.SensorFrameOffset),
                new(PhysicsGpuAbi.TargetRoute(ReadU32(span, offset + PhysicsGpuAbi.SensorTargetKindOffset)),
                    ReadU32(span, offset + PhysicsGpuAbi.SensorTargetOffset), _targetClasses),
                (SensorParticipation)ReadU32(span, offset + PhysicsGpuAbi.SensorParticipationOffset), position, rotation,
                ReadVector(span, offset + PhysicsGpuAbi.SensorMinimumOffset), ReadVector(span, offset + PhysicsGpuAbi.SensorMaximumOffset),
                ReadF32(span, offset + PhysicsGpuAbi.SensorSpeedLimitOffset), new(ReadF32(span, offset + PhysicsGpuAbi.SensorDwellOffset)),
                (ResidenceOccupancy)ReadU32(span, offset + PhysicsGpuAbi.SensorOccupancyOffset));
        }
        _residencePairs.Clear();
        foreach (var (key, state) in committed.Captures)
            _residencePairs[key] = state.Residence with { OccurrenceCount = 0, EventOrdinal = 0, EventPhase = 0f };
    }

    /// <summary>Every residence pair's level at the substep endpoint <paramref name="ordinal"/>. Per sensor, the candidates are the
    /// bodies whose collider the query service finds: for <see cref="ResidenceOccupancy.CentreInVolume"/> the index's box query over the
    /// volume's world box grown by the origin reach R and the slop, then the centre test; for <see cref="ResidenceOccupancy.ShapeOverlap"/>
    /// the region query on the oriented box, where intersecting material occupies and an unresolved answer, a near miss too long to
    /// measure, does not. A target is admitted by the one selector rule and is never the frame body. A pair not occupied at this endpoint (including a committed pair the queries no longer
    /// find) is Outside.</summary>
    private void EvaluateResidence(uint ordinal)
    {
        if (_residenceRows.Length == 0) return;
        _occupiedPairs.Clear();
        var reach = new Vector3(Spatial.OriginReach + SpatialIndex.Slop);
        foreach (var row in _residenceRows)
        {
            var frame = _allBodies[row.Frame];
            var rotation = Quaternion.Normalize(Quaternion.Multiply(frame.Rotation, row.Rotation));
            var origin = frame.Position + WorkshopCollisionKernels.RotateVector(frame.Rotation, row.Position);
            var u0 = WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitX);
            var u1 = WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitY);
            var u2 = WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitZ);
            var centre = origin + WorkshopCollisionKernels.RotateVector(rotation, (row.Minimum + row.Maximum) * 0.5f);
            var half = (row.Maximum - row.Minimum) * 0.5f;
            _residenceBodies.Clear();
            if (row.Occupancy == ResidenceOccupancy.CentreInVolume)
            {
                var extent = Vector3.Abs(u0) * half.X + Vector3.Abs(u1) * half.Y + Vector3.Abs(u2) * half.Z;
                CollectBodies(centre - extent - reach, centre + extent + reach, QueryUser.Residence, _residenceBodies);
            }
            else
            {
                _residenceRegion[0] = new(ColliderShapeKind.Box, centre, u0, u1, u2, 0f, half.X, half.Y, half.Z);
                _queries.Region(_residenceRegion, _residenceHits, QueryUser.Residence);
                foreach (var hit in _residenceHits.Of(0))
                {
                    var body = Spatial.Collider(hit.Collider)!.Body;
                    if (hit.Result == MaterialQueryResult.Intersecting && body.Motion == RigidMotionKind.Dynamic)
                        _residenceBodies.Add(body.DynamicIndex);
                }
            }
            foreach (var d in _residenceBodies.Items)
            {
                var body = _dynamicBodies[d];
                if (!IPhysicsSceneDeclaration.CaptureParticipationAdmitted(row.Participation, body.HasParticipatingMaterial) ||
                    !ContactQualification.Admits(row.Target, row.Frame, body)) continue;
                if (row.Occupancy == ResidenceOccupancy.CentreInVolume &&
                    !Within(WorkshopCollisionKernels.InvRotateVector(rotation, body.Position - origin), row.Minimum, row.Maximum)) continue;
                var key = new CapturePairKey(row.Id, new(body.Id));
                _occupiedPairs.Add(key);
                var known = _residencePairs.TryGetValue(key, out var previous);
                if (!known) previous = new(key.Policy, key.Target, ResidencePhase.Outside, 0, 0, 0f, 0, 0f, 0, 0f);
                var next = Occupied(previous, RelativeVelocity(frame, body).Length() <= row.SpeedLimit, ordinal, row.Dwell);
                if (known || next.Phase != ResidencePhase.Outside) _residencePairs[key] = next;
            }
        }
        _vacatedPairs.Clear();
        foreach (var (key, pair) in _residencePairs)
            if (pair.Phase != ResidencePhase.Outside && !_occupiedPairs.Contains(key)) _vacatedPairs.Add(key);
        foreach (var key in _vacatedPairs) _residencePairs[key] = Vacated(_residencePairs[key]);
    }

    /// <summary>The tick's pair levels committed (D6, D7): each pair with its capture latch, which consumes the tick's first qualification
    /// once per Run; an Outside pair whose latch is Clear is dropped. The header's captured count is the tick's qualifications.</summary>
    private void CommitResidence(Span<byte> span, PhysicsInteractionSnapshot committed,
        ImmutableDictionary<CapturePairKey, CapturePairState>.Builder captures)
    {
        var total = 0u;
        foreach (var (key, residence) in _residencePairs)
        {
            var (_, prior) = committed.Capture(key);
            var consumed = prior.Consume(residence);
            if (residence.Phase == ResidencePhase.Outside && consumed.Phase == CaptureLatchPhase.Clear) captures.Remove(key);
            else captures[key] = new(residence, consumed);
            total = checked(total + residence.OccurrenceCount);
        }
        WriteU32(span, PhysicsGpuAbi.HeaderCapturedCountOffset, total);
    }

    /// <summary>D7's level for an occupied endpoint: Qualified holds whatever the speed; otherwise a body over the speed limit is Outside,
    /// and one within it dwells from its first inside endpoint and qualifies once the dwell is met. The tick's first qualification is its
    /// event; every qualification moves the latest qualification.</summary>
    private static ResidenceRead Occupied(ResidenceRead previous, bool withinLimit, uint ordinal, DurationSeconds dwell)
    {
        if (previous.Phase == ResidencePhase.Qualified) return previous;
        if (!withinLimit) return Vacated(previous);
        var (startOrdinal, startPhase) = previous.Phase == ResidencePhase.Dwelling ? (previous.StartOrdinal, previous.StartPhase) : (ordinal, 0f);
        var dwelling = previous with { Phase = ResidencePhase.Dwelling, StartOrdinal = startOrdinal, StartPhase = startPhase };
        if (!ResidenceRead.ReachesDwell(new(startOrdinal, startPhase), new(ordinal), dwell)) return dwelling;
        var first = previous.OccurrenceCount == 0;
        return dwelling with
        {
            Phase = ResidencePhase.Qualified, OccurrenceCount = 1,
            EventOrdinal = first ? ordinal : previous.EventOrdinal, EventPhase = first ? 0f : previous.EventPhase,
            LatestOrdinal = ordinal, LatestPhase = 0f
        };
    }

    private static ResidenceRead Vacated(ResidenceRead pair) => pair with { Phase = ResidencePhase.Outside, StartOrdinal = 0, StartPhase = 0f };

    private static bool Within(Vector3 local, Vector3 minimum, Vector3 maximum) =>
        local.X >= minimum.X && local.X <= maximum.X && local.Y >= minimum.Y && local.Y <= maximum.Y &&
        local.Z >= minimum.Z && local.Z <= maximum.Z;

    /// <summary>A passage aperture row, decoded once a tick: identity, frame slot and identity, frame-local pose, radius, rearm
    /// clearance and minimum crossing speed.</summary>
    private readonly record struct PassageRow(GpuPassageSensorId Id, int Frame, GpuBodyId FrameId, Vector3 Position, Quaternion Rotation,
        float Radius, float Rearm, float Minimum);

    /// <summary>A pair's working state: its phase, its passes this Run, and whether it ended its last evaluated substep armed inside
    /// its rearm band (the one armed state its next start pose cannot infer).</summary>
    private readonly record struct PassagePair(PassageSensorPhase Phase, ulong Count, bool ArmedInBand);

    /// <summary>A body found in an aperture's approach box at the substep head, with its start origin in the aperture's coordinates.</summary>
    private readonly record struct PassageCandidate(int Row, int Body, Vector3 Start);

    private PassageRow[] _passageRows = [];
    /// <summary>The largest passage reach over the tick's dynamic bodies (each enabled collider's reach plus its offset), taken in the
    /// collider decode; it grows every approach box's upstream face so a body's first sight upstream infers its arming.</summary>
    private float _maxPassageReach;
    private readonly Dictionary<PassagePairKey, PassagePair> _passagePairs = [];
    private readonly List<PassageCandidate> _passageCandidates = new(16);
    private readonly HashSet<PassagePairKey> _passageSeen = [];
    private readonly List<PassagePairKey> _passageVacated = new(4);
    private readonly List<PassageSensorRead> _passageFired = new(4);
    private readonly BodySet _passageBodies = new();

    /// <summary>The tick's passage decode: each aperture row once, and the committed pairs as the tick's starting scratch.</summary>
    private void BeginPassage(ReadOnlySpan<byte> span, PhysicsWorldLayout layout, PhysicsInteractionSnapshot committed)
    {
        if (_passageRows.Length != layout.Passages) _passageRows = new PassageRow[layout.Passages];
        for (var i = 0; i < layout.Passages; i++)
        {
            var offset = layout.PassageOffset(i);
            var frame = (int)ReadU32(span, offset + PhysicsGpuAbi.PassageFrameOffset);
            var (position, rotation) = ReadPose(span, offset + PhysicsGpuAbi.PassagePoseOffset);
            _passageRows[i] = new(new(BinaryPrimitives.ReadUInt64LittleEndian(span[(offset + PhysicsGpuAbi.RecordIdentityOffset)..])), frame,
                new(BinaryPrimitives.ReadUInt64LittleEndian(span[(layout.BodyOffset(frame) + PhysicsGpuAbi.RecordIdentityOffset)..])),
                position, rotation, ReadF32(span, offset + PhysicsGpuAbi.PassageRadiusOffset),
                ReadF32(span, offset + PhysicsGpuAbi.PassageRearmOffset), ReadF32(span, offset + PhysicsGpuAbi.PassageMinimumSpeedOffset));
        }
        _passagePairs.Clear();
        _passageFired.Clear();
        foreach (var (key, state) in committed.Passages.States) _passagePairs[key] = new(state.Phase, state.PassedCount, false);
    }

    /// <summary>The substep head's approach candidates (D13): per aperture, the bodies whose collider the index's box query finds in the
    /// aperture's approach box [−rearm − reach, 0] × [−r, r]², taken in the frame's current pose and grown by the origin reach R, the
    /// slop, the substep's linear sweep at the admitted speed ceiling for both body and frame, and the box's rotational sweep about the
    /// frame's centre of mass (|ω_f| × its farthest point's distance × h), so an aperture swung by a spinning frame still finds what it
    /// sweeps over; each candidate keeps only its start origin in the aperture's coordinates. The frame body is never its own aperture's participant.</summary>
    private void BeginPassageSubstep()
    {
        _passageCandidates.Clear();
        if (_passageRows.Length == 0) return;
        var linear = Spatial.OriginReach + SpatialIndex.Slop + 2f * LinearVelocity.MaximumSpeed * WorkshopConstraintSolver.SubstepSeconds;
        for (var r = 0; r < _passageRows.Length; r++)
        {
            var row = _passageRows[r];
            var (origin, rotation) = AperturePose(row);
            var minimum = new Vector3(-row.Rearm - _maxPassageReach, -row.Radius, -row.Radius);
            var maximum = new Vector3(0f, row.Radius, row.Radius);
            var centre = origin + WorkshopCollisionKernels.RotateVector(rotation, (minimum + maximum) * 0.5f);
            var half = (maximum - minimum) * 0.5f;
            var extent = Vector3.Abs(WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitX)) * half.X +
                Vector3.Abs(WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitY)) * half.Y +
                Vector3.Abs(WorkshopCollisionKernels.RotateVector(rotation, Vector3.UnitZ)) * half.Z;
            // The box's farthest point from the frame's centre of mass travels at most |ω_f| × that distance in the substep.
            var frame = _allBodies[row.Frame];
            var swept = frame.AngularVelocity.Length() * ((centre - frame.CentreOfMass).Length() + half.Length()) *
                WorkshopConstraintSolver.SubstepSeconds;
            var grow = new Vector3(linear + swept);
            _passageBodies.Clear();
            CollectBodies(centre - extent - grow, centre + extent + grow, QueryUser.Passage, _passageBodies);
            foreach (var d in _passageBodies.Items)
            {
                var body = _dynamicBodies[d];
                if (body.BodySlot == row.Frame) continue;
                _passageCandidates.Add(new(r, d, WorkshopCollisionKernels.InvRotateVector(rotation, body.Position - origin)));
            }
        }
    }

    /// <summary>The crossings of the substep ending at <paramref name="ordinal"/> (D12): each candidate's origin segment in its aperture's
    /// coordinates, the frame pose taken at each endpoint. Either endpoint upstream of rearm clearance plus the body's reach arms the
    /// pair, so a pair first seen, or seen again after it was forgotten, infers its arming from its start exactly as a new pair does.
    /// An armed segment crossing x = 0 inside the bore counts when its frame-local speed reaches the minimum, and disarms; below the
    /// minimum it publishes nothing and stays armed; outside the bore it disarms. A remembered pair no candidate carried this substep
    /// forgets its phase and keeps its passes.</summary>
    private void EvaluatePassage(uint ordinal)
    {
        if (_passageRows.Length == 0) return;
        _passageSeen.Clear();
        foreach (var candidate in _passageCandidates)
        {
            var row = _passageRows[candidate.Row];
            var body = _dynamicBodies[candidate.Body];
            var (origin, rotation) = AperturePose(row);
            var (found, collider, reach) = PassageParticipant(body);
            if (!found) continue;
            var start = candidate.Start;
            var end = WorkshopCollisionKernels.InvRotateVector(rotation, body.Position - origin);
            var threshold = -row.Rearm - reach;
            var key = new PassagePairKey(row.Id, new(body.Id));
            _passageSeen.Add(key);
            var known = _passagePairs.TryGetValue(key, out var pair);
            var phase = known ? pair.Phase : PassageSensorPhase.Unarmed;
            var count = known ? pair.Count : 0UL;
            if (start.X < threshold || end.X < threshold) phase = PassageSensorPhase.Armed;
            if (phase == PassageSensorPhase.Armed && start.X <= 0f && end.X > 0f)
            {
                var distance = end.X - start.X;
                var t = distance > 1e-6f ? Math.Clamp(-start.X / distance, 0f, 1f) : 0f;
                var y = start.Y + t * (end.Y - start.Y);
                var z = start.Z + t * (end.Z - start.Z);
                var speed = Math.Clamp(MathF.Abs(distance * WorkshopCadenceSettings.PhysicalFrequency), 0f, PhysicsGpuAbi.PassageSpeedCeiling);
                if (y * y + z * z > row.Radius * row.Radius) phase = PassageSensorPhase.Unarmed;
                else if (ContactQualification.Reaches(speed, row.Minimum))
                {
                    count = checked(count + 1);
                    phase = PassageSensorPhase.Unarmed;
                    _passageFired.Add(new(row.Id, row.FrameId, new(body.Id), collider, PassageSensorPhase.Fired, ordinal, 0f, new(speed), default));
                }
            }
            _passagePairs[key] = new(phase, count, phase == PassageSensorPhase.Armed && end.X >= threshold);
        }
        _passageVacated.Clear();
        foreach (var key in _passagePairs.Keys)
            if (!_passageSeen.Contains(key)) _passageVacated.Add(key);
        foreach (var key in _passageVacated)
        {
            var pair = _passagePairs[key];
            if (pair.Count == 0) _passagePairs.Remove(key);
            else _passagePairs[key] = new(PassageSensorPhase.Unarmed, pair.Count, false);
        }
    }

    /// <summary>The tick's passage state committed (D14): the pairs with passes or armed inside their band, each aperture's sequence,
    /// and the tick's crossings numbered per aperture in <see cref="PassageSensorRead.CompareWithinAperture"/> order. The committed
    /// persistent maps change only where an entry changed, and a tick with no crossing and no changed pair after a quiet tick keeps the
    /// committed state itself.</summary>
    private PhysicsPassageState CommitPassage(PhysicsInteractionSnapshot committed)
    {
        if (_passageRows.Length == 0) return PhysicsPassageState.Empty;
        var prior = committed.Passages;
        var states = prior.States;
        foreach (var (key, pair) in _passagePairs)
        {
            if (pair.Count == 0 && !pair.ArmedInBand)
            {
                states = states.Remove(key);
                continue;
            }
            var state = new PassageBodyState(key.Sensor, key.Body, pair.Phase, pair.Count);
            if (!states.TryGetValue(key, out var kept) || kept != state) states = states.SetItem(key, state);
        }
        foreach (var (key, _) in prior.States)
            if (!_passagePairs.ContainsKey(key)) states = states.Remove(key);
        if (_passageFired.Count == 0)
            return prior.Fired.IsEmpty && ReferenceEquals(states, prior.States) ? prior : new(states, prior.Sequences, []);
        _passageFired.Sort(static (a, b) =>
        {
            var order = a.Id.Value.CompareTo(b.Id.Value);
            return order != 0 ? order : PassageSensorRead.CompareWithinAperture(new(a.EventOrdinal, a.EventPhase), a.Body, a.Collider,
                new(b.EventOrdinal, b.EventPhase), b.Body, b.Collider);
        });
        var sequences = prior.Sequences;
        var fired = ImmutableArray.CreateBuilder<PassageSensorRead>(_passageFired.Count);
        foreach (var read in _passageFired)
        {
            var next = new PassageSequence(checked(sequences.GetValueOrDefault(read.Id).Value + 1));
            sequences = sequences.SetItem(read.Id, next);
            fired.Add(read with { Sequence = next });
        }
        return new(states, sequences, fired.MoveToImmutable());
    }

    /// <summary>An aperture's world origin and rotation in its frame body's current pose.</summary>
    private (Vector3 Origin, Quaternion Rotation) AperturePose(PassageRow row)
    {
        var frame = _allBodies[row.Frame];
        return (frame.Position + WorkshopCollisionKernels.RotateVector(frame.Rotation, row.Position),
            Quaternion.Normalize(Quaternion.Multiply(frame.Rotation, row.Rotation)));
    }

    /// <summary>A participant's reported collider (the lowest-identity enabled one, <see cref="SensorColliderSelection"/>) and its reach
    /// about its origin: the largest enabled collider's passage reach plus that collider's offset. A body with no enabled collider
    /// is not a participant.</summary>
    private (bool Found, GpuColliderId Collider, float Reach) PassageParticipant(SimBody body)
    {
        var selection = new SensorColliderSelection(ActivationSensor.Passage);
        var reach = 0f;
        foreach (var slot in Spatial.BodyColliders(body.BodySlot))
        {
            if (Spatial.Collider(slot) is not { } collider || collider.Participation == CollisionParticipation.Disabled) continue;
            selection.Visit(new(collider.Id), collider.Participation);
            reach = MathF.Max(reach, PassageReach(collider));
        }
        return (selection.Found, selection.Collider, reach);
    }

    /// <summary>One collider's passage reach about its body origin: its kind's containing-ball reach plus its offset.</summary>
    private static float PassageReach(SimCollider collider) =>
        ShapeGeometry.Row(collider.Shape).PassageReach(collider.Radius,
            new(collider.Hx, collider.Hy, collider.Hz)) + new Vector3(collider.Tx, collider.Ty, collider.Tz).Length();

    /// <summary>D5's one relative-velocity rule: the body's centre-of-mass velocity less the frame's velocity at that same point,
    /// v_rel = v_b − (v_f + ω_f × (c_b − c_f)), with c_b and c_f the centres of mass (the points their linear velocities are of), so
    /// a body moving rigidly with its frame reads zero.</summary>
    private static Vector3 RelativeVelocity(SimBody frame, SimBody body) =>
        body.LinearVelocity - (frame.LinearVelocity + Vector3.Cross(frame.AngularVelocity, body.CentreOfMass - frame.CentreOfMass));
}
