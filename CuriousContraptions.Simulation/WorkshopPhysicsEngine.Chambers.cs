using System;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private MaterialQueryWorkspace _materialQueries = new MaterialQueryWorkspace();

    private void EvaluateChambers(Span<byte> world, in PhysicsWorldLayout layout)
    {
        if (layout.ChamberRegions == 0) return;
        _ = Scratch(ref _chamberPhases, layout.ChamberRegions);
        foreach (var collider in _colliders) WorkshopCollisionKernels.RefreshCollider(collider);
        for (var index = 0; index < layout.ChamberRegions; index++)
            EvaluateChamber(world, in layout, index);
    }

    private void EvaluateClearances(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var index = 0; index < layout.FiniteWorkActuators; index++)
        {
            var actuator = world.Slice(layout.FiniteWorkActuatorOffset(index), PhysicsGpuAbi.FiniteWorkActuatorBytes);
            var chamber = world.Slice(layout.ChamberRegionOffset((int)ReadU32(actuator, PhysicsGpuAbi.ActuatorRegionOffset)),
                PhysicsGpuAbi.ChamberRegionBytes);
            var clearance = FiniteWorkClearance.NotApplicable;
            if ((ChamberPhase)ReadU32(chamber, PhysicsGpuAbi.ChamberPhaseOffset) == ChamberPhase.Seated)
            {
                var payload = _allBodies[(int)ReadU32(chamber, PhysicsGpuAbi.ChamberCandidateOffset)];
                var frame = _allBodies[(int)ReadU32(chamber, PhysicsGpuAbi.ChamberFrameOffset)];
                clearance = PayloadExitClearance(payload, frame, ChamberShape(chamber, frame),
                    ReadF32(actuator, PhysicsGpuAbi.ActuatorPaddingDistanceOffset)) switch
                {
                    MaterialQueryResult.Clear => FiniteWorkClearance.Clear,
                    MaterialQueryResult.Intersecting => FiniteWorkClearance.Obstructed,
                    MaterialQueryResult.Unresolved => FiniteWorkClearance.GeometryUnresolved,
                    _ => throw new InvalidOperationException("Undefined material query result.")
                };
            }
            WriteU32(actuator, PhysicsGpuAbi.ActuatorClearanceOffset, (uint)clearance);
        }
    }

    /// <summary>Region <paramref name="index"/>'s sampled phase (its occupancy and seating), kept for L4's admission, and its committed
    /// observation: <c>Departing</c> while <see cref="ChamberDepartures"/> holds its departure, whatever its occupancy, with the
    /// departing payload its departure's.</summary>
    private void EvaluateChamber(Span<byte> world, in PhysicsWorldLayout layout, int index)
    {
        var row = world.Slice(layout.ChamberRegionOffset(index), PhysicsGpuAbi.ChamberRegionBytes);
        var frame = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.ChamberFrameOffset)];
        var collider = _colliders[(int)ReadU32(row, PhysicsGpuAbi.ChamberColliderOffset)];
        var departing = _chamberDepartures.TryPayload(index, out var payload) ? payload : PhysicsGpuAbi.NoBody;
        if ((SensorParticipation)ReadU32(row, PhysicsGpuAbi.ChamberParticipationOffset) == SensorParticipation.Disabled ||
            collider.Participation == CollisionParticipation.Disabled)
        {
            _chamberPhases[index] = ChamberPhase.Empty;
            WriteChamber(row, departing != PhysicsGpuAbi.NoBody ? ChamberPhase.Departing : ChamberPhase.Empty, 0, PhysicsGpuAbi.NoBody, departing);
            return;
        }
        var region = ChamberShape(row, frame);
        var occupancy = ChamberOccupancy(world, in layout, row, region, frame);
        var phase = occupancy.Unresolved ? ChamberPhase.GeometryUnresolved : occupancy.Count switch
        {
            0 => ChamberPhase.Empty,
            1 => SeatInChamber(row, region, frame, _allBodies[(int)occupancy.Candidate]),
            _ => ChamberPhase.Ambiguous
        };
        _chamberPhases[index] = phase;
        var resolved = phase != ChamberPhase.GeometryUnresolved;
        WriteChamber(row, departing != PhysicsGpuAbi.NoBody ? ChamberPhase.Departing : phase, resolved ? occupancy.Count : 0,
            resolved ? occupancy.Candidate : PhysicsGpuAbi.NoBody, departing);
    }

    private readonly record struct Occupancy(uint Count, uint Candidate, bool Unresolved);

    /// <summary>The region's occupants (Physics Core §5.5, finite-work actuator), geometry first: the occupancy is unresolved when any
    /// target body's overlap with the region, or any occupant's containment in it, is unresolved, so an unresolved seat test reads
    /// before the occupant count. Occupants are dynamic target bodies, so a region naming a static body has none and reads Empty.</summary>
    private Occupancy ChamberOccupancy(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout, ReadOnlySpan<byte> row, HollowPartner region,
        SimBody frame)
    {
        var count = 0u; var candidate = PhysicsGpuAbi.NoBody; var unresolved = false;
        var allowance = ReadF32(row, PhysicsGpuAbi.ChamberAllowanceOffset);
        var rawTargetKind = ReadU32(row, PhysicsGpuAbi.ChamberTargetKindOffset);
        var target = ReadU32(row, PhysicsGpuAbi.ChamberTargetOffset);
        foreach (var body in _dynamicBodies)
        {
            if (body == frame || !PhysicsGpuAbi.MatchesTarget(world, in layout, rawTargetKind, target, (uint)body.BodySlot)) continue;
            var overlap = BodyRegionOverlap(body, region);
            if (overlap == MaterialQueryResult.Unresolved) { unresolved = true; continue; }
            if (overlap != MaterialQueryResult.Intersecting) continue;
            count++;
            candidate = count == 1 ? (uint)body.BodySlot : PhysicsGpuAbi.NoBody;
            unresolved |= ContainmentUnresolved(body, region, allowance);
        }
        return new(count, candidate, unresolved);
    }

    private bool ContainmentUnresolved(SimBody body, HollowPartner region, float allowance)
    {
        foreach (var collider in _colliders)
            if (collider.Body == body && collider.Participation != CollisionParticipation.Disabled &&
                _materialQueries.ContainsMaterial(region, WorkshopCollisionKernels.Partner(collider), allowance) == MaterialContainmentResult.Unresolved)
                return true;
        return false;
    }

    private MaterialQueryResult BodyRegionOverlap(SimBody body, HollowPartner region)
    {
        var unresolved = false;
        foreach (var collider in _colliders)
        {
            if (collider.Body != body || collider.Participation == CollisionParticipation.Disabled) continue;
            var result = _materialQueries.SweepMaterial(WorkshopCollisionKernels.Partner(collider), region, Vector3.Zero);
            if (result == MaterialQueryResult.Intersecting) return result;
            unresolved |= result == MaterialQueryResult.Unresolved;
        }
        return unresolved ? MaterialQueryResult.Unresolved : MaterialQueryResult.Clear;
    }

    private ChamberPhase SeatInChamber(ReadOnlySpan<byte> row, HollowPartner region, SimBody frame, SimBody payload)
    {
        var allowance = ReadF32(row, PhysicsGpuAbi.ChamberAllowanceOffset);
        var minimum = new Vector2(float.PositiveInfinity); var maximum = new Vector2(float.NegativeInfinity);
        var inside = true;
        foreach (var collider in _colliders)
        {
            if (collider.Body != payload || collider.Participation == CollisionParticipation.Disabled) continue;
            var shape = WorkshopCollisionKernels.Partner(collider);
            // The occupancy has resolved every occupant's containment (ChamberOccupancy).
            inside &= _materialQueries.ContainsMaterial(region, shape, allowance) == MaterialContainmentResult.Inside;
            minimum = Vector2.Min(minimum, new(
                Vector3.Dot(MaterialSupport.Point(shape, -region.U0) - region.Position, region.U0),
                Vector3.Dot(MaterialSupport.Point(shape, -region.U2) - region.Position, region.U2)));
            maximum = Vector2.Max(maximum, new(
                Vector3.Dot(MaterialSupport.Point(shape, region.U0) - region.Position, region.U0),
                Vector3.Dot(MaterialSupport.Point(shape, region.U2) - region.Position, region.U2)));
        }
        var width = maximum - minimum;
        var low = ReadF32(row, PhysicsGpuAbi.ChamberMinimumWidthOffset);
        var high = ReadF32(row, PhysicsGpuAbi.ChamberMaximumWidthOffset);
        var carrierVelocity = frame.LinearVelocity + Vector3.Cross(frame.AngularVelocity, payload.CentreOfMass - frame.CentreOfMass);
        var relativeSpeed = (payload.LinearVelocity - carrierVelocity).Length();
        return inside && width.X >= low && width.X <= high && width.Y >= low && width.Y <= high &&
            relativeSpeed <= ReadF32(row, PhysicsGpuAbi.ChamberSpeedOffset) ? ChamberPhase.Seated : ChamberPhase.Loading;
    }


    private MaterialQueryResult PayloadExitClearance(SimBody payload, SimBody frame, HollowPartner region, float padding)
    {
        var rear = float.PositiveInfinity;
        foreach (var collider in _colliders)
        {
            if (collider.Body != payload || collider.Participation == CollisionParticipation.Disabled) continue;
            var support = MaterialSupport.Point(WorkshopCollisionKernels.Partner(collider), -region.U1);
            rear = MathF.Min(rear, Vector3.Dot(support - region.Position, region.U1));
        }
        // Translate the complete participating material until its rearmost support clears the muzzle.
        var distance = MathF.Max(0f, region.Hy - rear + padding);
        if (!float.IsFinite(distance)) return MaterialQueryResult.Unresolved;
        var translation = region.U1 * distance;
        var unresolved = false;
        foreach (var moving in _colliders)
        {
            if (moving.Body != payload || moving.Participation == CollisionParticipation.Disabled) continue;
            var shape = WorkshopCollisionKernels.Partner(moving);
            foreach (var obstacle in _colliders)
            {
                if (obstacle.Body == payload || obstacle.Body == frame ||
                    obstacle.Participation == CollisionParticipation.Disabled) continue;
                var result = _materialQueries.SweepMaterial(shape, WorkshopCollisionKernels.Partner(obstacle), translation);
                if (result == MaterialQueryResult.Intersecting) return result;
                unresolved |= result == MaterialQueryResult.Unresolved;
            }
        }
        return unresolved ? MaterialQueryResult.Unresolved : MaterialQueryResult.Clear;
    }

    private static HollowPartner ChamberShape(ReadOnlySpan<byte> row, SimBody frame)
    {
        var (position, rotation) = ReadPose(row, PhysicsGpuAbi.ChamberPoseOffset);
        var turn = Quaternion.Normalize(Quaternion.Multiply(frame.Rotation, rotation));
        return new(CuriousContraptions.Gpu.ColliderShapeKind.Cylinder, frame.Position + Vector3.Transform(position, frame.Rotation),
            Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn),
            ReadF32(row, PhysicsGpuAbi.ChamberRadiusOffset), 0f, ReadF32(row, PhysicsGpuAbi.ChamberHalfLengthOffset), 0f);
    }

    private static void WriteChamber(Span<byte> row, ChamberPhase phase, uint count, uint candidate, uint departing)
    {
        WriteU32(row, PhysicsGpuAbi.ChamberPhaseOffset, (uint)phase);
        WriteU32(row, PhysicsGpuAbi.ChamberOccupancyOffset, count);
        WriteU32(row, PhysicsGpuAbi.ChamberCandidateOffset, candidate);
        WriteU32(row, PhysicsGpuAbi.ChamberDepartingOffset, departing);
    }
}
