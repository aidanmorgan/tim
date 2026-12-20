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
                    ReadU32(span, offset + PhysicsGpuAbi.SensorTargetOffset)),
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
    /// the region query on the oriented box, where intersecting or unresolved material occupies. A target is admitted by the one
    /// selector rule and is never the frame body. A pair not occupied at this endpoint (including a committed pair the queries no longer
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
                _residenceRegion[0] = new(CuriousContraptions.Gpu.ColliderShapeKind.Box, centre, u0, u1, u2, 0f, half.X, half.Y, half.Z);
                _queries.Region(_residenceRegion, _residenceHits, QueryUser.Residence);
                foreach (var hit in _residenceHits.Of(0))
                {
                    var body = Spatial.Collider(hit.Collider)!.Body;
                    if (body.Motion == RigidMotionKind.Dynamic) _residenceBodies.Add(body.DynamicIndex);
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

    /// <summary>D5's one relative-velocity rule: the body's velocity less the frame's velocity at the body's position,
    /// v_rel = v_b − (v_f + ω_f × (x_b − x_f)), with x_f the frame's centre of mass (the point its linear velocity is of).</summary>
    private static Vector3 RelativeVelocity(SimBody frame, SimBody body) =>
        body.LinearVelocity - (frame.LinearVelocity + Vector3.Cross(frame.AngularVelocity, body.Position - frame.CentreOfMass));
}
