using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private MaterialQueryWorkspace _materialQueries = new MaterialQueryWorkspace();
    private readonly QueryResults<RegionHit> _chamberHits = new();
    private readonly List<(SimBody Body, MaterialQueryResult Overlap)> _chamberBodies = [];
    private readonly List<int> _clearanceObstacles = [];

    /// <summary>Each chamber region's phase, on the index's latest sync (D5): in a substep, the sync after its gas step; after the tick's
    /// substeps, the sync after the last integration.</summary>
    private void EvaluateChambers(Span<byte> world, in PhysicsWorldLayout layout)
    {
        if (layout.ChamberRegions == 0) return;
        _ = Scratch(ref _chamberPhases, layout.ChamberRegions);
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
        var collider = _colliderPool[(int)ReadU32(row, PhysicsGpuAbi.ChamberColliderOffset)];
        var departing = _chamberDepartures.TryPayload(index, out var payload) ? payload : PhysicsGpuAbi.NoBody;
        if ((SensorParticipation)ReadU32(row, PhysicsGpuAbi.ChamberParticipationOffset) == SensorParticipation.Disabled ||
            collider.Participation == CollisionParticipation.Disabled)
        {
            _chamberPhases[index] = ChamberPhase.Empty;
            WriteChamber(row, departing != PhysicsGpuAbi.NoBody ? ChamberPhase.Departing : ChamberPhase.Empty, 0, PhysicsGpuAbi.NoBody, departing);
            return;
        }
        var region = ChamberShape(row, frame);
        var occupancy = ChamberOccupancy(world, in layout, row, region.Partner, frame);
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
    /// before the occupant count. Occupants are dynamic target bodies, so a region naming a static body has none and reads Empty. The
    /// region query (ENGINE-SPATIAL-QUERIES D10) finds the colliders whose material meets the region; a body overlaps when any of its
    /// colliders intersects, and is unresolved when none does and one is unresolved.</summary>
    private Occupancy ChamberOccupancy(ReadOnlySpan<byte> world, in PhysicsWorldLayout layout, ReadOnlySpan<byte> row, HollowPartner region,
        SimBody frame)
    {
        var allowance = ReadF32(row, PhysicsGpuAbi.ChamberAllowanceOffset);
        var rawTargetKind = ReadU32(row, PhysicsGpuAbi.ChamberTargetKindOffset);
        var target = ReadU32(row, PhysicsGpuAbi.ChamberTargetOffset);
        _queries.Region(new ReadOnlySpan<HollowPartner>(in region), _chamberHits, QueryUser.Chambers);
        _chamberBodies.Clear();
        foreach (var hit in _chamberHits.Of(0))
        {
            var body = _colliderPool[hit.Collider].Body;
            if (body.Motion != RigidMotionKind.Dynamic || body == frame ||
                !PhysicsGpuAbi.MatchesTarget(world, in layout, rawTargetKind, target, (uint)body.BodySlot)) continue;
            var found = false;
            for (var i = 0; i < _chamberBodies.Count && !found; i++)
            {
                if (_chamberBodies[i].Body != body) continue;
                found = true;
                if (hit.Result == MaterialQueryResult.Intersecting) _chamberBodies[i] = (body, MaterialQueryResult.Intersecting);
            }
            if (!found) _chamberBodies.Add((body, hit.Result));
        }
        var count = 0u; var candidate = PhysicsGpuAbi.NoBody; var unresolved = false;
        foreach (var (body, overlap) in _chamberBodies)
        {
            if (overlap == MaterialQueryResult.Unresolved) { unresolved = true; continue; }
            count++;
            candidate = count == 1 ? (uint)body.BodySlot : PhysicsGpuAbi.NoBody;
            unresolved |= ContainmentUnresolved(body, region, allowance);
        }
        return new(count, candidate, unresolved);
    }

    private bool ContainmentUnresolved(SimBody body, HollowPartner region, float allowance)
    {
        foreach (var slot in Spatial.BodyColliders(body.BodySlot))
        {
            var collider = _colliderPool[slot];
            if (collider.Participation != CollisionParticipation.Disabled &&
                _materialQueries.ContainsMaterial(region, WorkshopCollisionKernels.Partner(collider), allowance) == MaterialContainmentResult.Unresolved)
                return true;
        }
        return false;
    }

    /// <summary>Whether the region's one occupant is seated: its material inside the region, both of its support widths across the
    /// exit's two transverse axes within the declared range (D14), and its speed relative to the carrier within the declared limit.</summary>
    private ChamberPhase SeatInChamber(ReadOnlySpan<byte> row, ChamberGeometry region, SimBody frame, SimBody payload)
    {
        var allowance = ReadF32(row, PhysicsGpuAbi.ChamberAllowanceOffset);
        var minimum = new Vector2(float.PositiveInfinity); var maximum = new Vector2(float.NegativeInfinity);
        var inside = true;
        var centre = region.Partner.Position;
        foreach (var slot in Spatial.BodyColliders(payload.BodySlot))
        {
            var collider = _colliderPool[slot];
            if (collider.Participation == CollisionParticipation.Disabled) continue;
            var shape = WorkshopCollisionKernels.Partner(collider);
            // The occupancy has resolved every occupant's containment (ChamberOccupancy).
            inside &= _materialQueries.ContainsMaterial(region.Partner, shape, allowance) == MaterialContainmentResult.Inside;
            minimum = Vector2.Min(minimum, new(
                Vector3.Dot(MaterialSupport.Point(shape, -region.Across) - centre, region.Across),
                Vector3.Dot(MaterialSupport.Point(shape, -region.Beside) - centre, region.Beside)));
            maximum = Vector2.Max(maximum, new(
                Vector3.Dot(MaterialSupport.Point(shape, region.Across) - centre, region.Across),
                Vector3.Dot(MaterialSupport.Point(shape, region.Beside) - centre, region.Beside)));
        }
        var width = maximum - minimum;
        var low = ReadF32(row, PhysicsGpuAbi.ChamberMinimumWidthOffset);
        var high = ReadF32(row, PhysicsGpuAbi.ChamberMaximumWidthOffset);
        var carrierVelocity = frame.LinearVelocity + Vector3.Cross(frame.AngularVelocity, payload.CentreOfMass - frame.CentreOfMass);
        var relativeSpeed = (payload.LinearVelocity - carrierVelocity).Length();
        return inside && width.X >= low && width.X <= high && width.Y >= low && width.Y <= high &&
            relativeSpeed <= ReadF32(row, PhysicsGpuAbi.ChamberSpeedOffset) ? ChamberPhase.Seated : ChamberPhase.Loading;
    }

    /// <summary>Whether the payload's complete participating material can translate along the region's exit direction until its rearmost
    /// support clears the exit face by the padding: the obstacles are the colliders whose tight boxes meet the payload's swept box (each
    /// moving collider's box at both ends of the translation, grown by the material query's separation), each then swept exactly. The
    /// first pair whose sweep is not clear decides: a shot blocked or unresolved is refused either way, so no question measures more
    /// than its clear pairs and one <see cref="MaterialSweepQuery.PointLimit"/>.</summary>
    private MaterialQueryResult PayloadExitClearance(SimBody payload, SimBody frame, ChamberGeometry region, float padding)
    {
        var moving = Spatial.BodyColliders(payload.BodySlot);
        var rear = float.PositiveInfinity;
        foreach (var slot in moving)
        {
            var collider = _colliderPool[slot];
            if (collider.Participation == CollisionParticipation.Disabled) continue;
            var support = MaterialSupport.Point(WorkshopCollisionKernels.Partner(collider), -region.Exit);
            rear = MathF.Min(rear, Vector3.Dot(support - region.Partner.Position, region.Exit));
        }
        // Translate the complete participating material until its rearmost support clears the exit face.
        var distance = MathF.Max(0f, region.Reach - rear + padding);
        if (!float.IsFinite(distance)) return MaterialQueryResult.Unresolved;
        var translation = region.Exit * distance;
        var (min, max) = (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));
        foreach (var slot in moving)
        {
            var collider = _colliderPool[slot];
            if (collider.Participation == CollisionParticipation.Disabled) continue;
            SpatialIndex.TightBounds(collider, out var low, out var high);
            min = Vector3.Min(min, Vector3.Min(low, low + translation));
            max = Vector3.Max(max, Vector3.Max(high, high + translation));
        }
        if (!(min.X <= max.X)) return MaterialQueryResult.Clear;
        var cull = new Vector3(2f * PhysicalTolerance.ContactSeparationMetres);
        _clearanceObstacles.Clear();
        Spatial.Overlapping(min - cull, max + cull, _clearanceObstacles, QueryUser.Chambers);
        var measured = _materialQueries.SweepPoints;
        var result = FirstObstruction(payload, frame, moving, translation);
        Spatial.Diagnostics.RecordExitSweep(_materialQueries.SweepPoints - measured);
        return result;
    }

    /// <summary>The first answer other than clear of a payload's enabled colliders swept against <see cref="_clearanceObstacles"/>.</summary>
    private MaterialQueryResult FirstObstruction(SimBody payload, SimBody frame, ReadOnlySpan<int> moving, Vector3 translation)
    {
        foreach (var slot in moving)
        {
            var mover = _colliderPool[slot];
            if (mover.Participation == CollisionParticipation.Disabled) continue;
            var shape = WorkshopCollisionKernels.Partner(mover);
            foreach (var other in _clearanceObstacles)
            {
                var obstacle = _colliderPool[other];
                if (obstacle.Body == payload || obstacle.Body == frame ||
                    obstacle.Participation == CollisionParticipation.Disabled) continue;
                var result = _materialQueries.SweepMaterial(shape, WorkshopCollisionKernels.Partner(obstacle), translation);
                if (result != MaterialQueryResult.Clear) return result;
            }
        }
        return MaterialQueryResult.Clear;
    }

    /// <summary>A chamber region posed in the world (D14): its material partner (a box's half sizes, or a cylinder's radius and half
    /// length about its local +Y), its exit direction (the declared face's outward normal), its reach (its half-extent along the exit)
    /// and the exit's two transverse axes, on which a payload's widths are measured.</summary>
    private readonly record struct ChamberGeometry(HollowPartner Partner, Vector3 Exit, float Reach, Vector3 Across, Vector3 Beside)
    {
        /// <summary>Whether <paramref name="point"/> lies inside the region's closed volume.</summary>
        public bool Contains(Vector3 point)
        {
            var offset = point - Partner.Position;
            var x = Vector3.Dot(offset, Partner.U0); var y = Vector3.Dot(offset, Partner.U1); var z = Vector3.Dot(offset, Partner.U2);
            return Partner.Shape == ColliderShapeKind.Box
                ? MathF.Abs(x) <= Partner.Hx && MathF.Abs(y) <= Partner.Hy && MathF.Abs(z) <= Partner.Hz
                : MathF.Abs(y) <= Partner.Hy && MathF.Sqrt(x * x + z * z) <= Partner.Radius;
        }
    }

    private static ChamberGeometry ChamberShape(ReadOnlySpan<byte> row, SimBody frame)
    {
        var (position, rotation) = ReadPose(row, PhysicsGpuAbi.ChamberPoseOffset);
        var turn = Quaternion.Normalize(Quaternion.Multiply(frame.Rotation, rotation));
        var centre = frame.Position + Vector3.Transform(position, frame.Rotation);
        var (u0, u1, u2) = (Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn));
        var half = new Vector3(ReadF32(row, PhysicsGpuAbi.ChamberHalfExtentsOffset), ReadF32(row, PhysicsGpuAbi.ChamberHalfExtentsOffset + 4),
            ReadF32(row, PhysicsGpuAbi.ChamberHalfExtentsOffset + 8));
        var partner = (ColliderShapeKind)ReadU32(row, PhysicsGpuAbi.ChamberShapeOffset) switch
        {
            ColliderShapeKind.Box => new HollowPartner(ColliderShapeKind.Box, centre, u0, u1, u2, 0f, half.X, half.Y, half.Z),
            ColliderShapeKind.Cylinder => new HollowPartner(ColliderShapeKind.Cylinder, centre, u0, u1, u2, half.X, 0f, half.Y, 0f),
            _ => throw new InvalidOperationException("A chamber region is a box or a cylinder.")
        };
        var (exit, reach, across, beside) = (BoxFace)ReadU32(row, PhysicsGpuAbi.ChamberExitOffset) switch
        {
            BoxFace.PositiveX => (u0, half.X, u1, u2),
            BoxFace.NegativeX => (-u0, half.X, u1, u2),
            BoxFace.PositiveY => (u1, half.Y, u0, u2),
            BoxFace.NegativeY => (-u1, half.Y, u0, u2),
            BoxFace.PositiveZ => (u2, half.Z, u0, u1),
            BoxFace.NegativeZ => (-u2, half.Z, u0, u1),
            _ => throw new InvalidOperationException("Undefined chamber exit face.")
        };
        return new(partner, exit, reach, across, beside);
    }

    private static void WriteChamber(Span<byte> row, ChamberPhase phase, uint count, uint candidate, uint departing)
    {
        WriteU32(row, PhysicsGpuAbi.ChamberPhaseOffset, (uint)phase);
        WriteU32(row, PhysicsGpuAbi.ChamberOccupancyOffset, count);
        WriteU32(row, PhysicsGpuAbi.ChamberCandidateOffset, candidate);
        WriteU32(row, PhysicsGpuAbi.ChamberDepartingOffset, departing);
    }
}
