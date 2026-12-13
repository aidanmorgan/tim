using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly ChamberDepartures _chamberDepartures = new();
    private readonly List<int> _finiteWorkSlots = [];
    private readonly List<FiniteWorkRequest> _finiteWorkRequests = [];
    private ChamberSample[] _chamberSamples = [];
    private ChamberPhase[] _chamberPhases = [];
    private FiniteWorkRequestResult[] _finiteWorkResults = [];
    private float[] _finiteWorkShots = [];

    /// <summary>The tick's <c>FiniteWorkActuator</c> release requests from the one physical request route, each actuator's slot in
    /// canonical order (its handle); they live for the tick's first substep, which admits them.</summary>
    private void CollectFiniteWorkRequests(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        _finiteWorkSlots.Clear();
        foreach (var request in inputs.PhysicalRequests)
            if (request.Target.Kind == PhysicalRequestTargetKind.FiniteWorkActuator)
                _finiteWorkSlots.Add(FiniteWorkSlot(world, layout, request.Target.Actuator));
        _finiteWorkSlots.Sort();
    }

    /// <summary>Samples each departing region at substep start (<see cref="ChamberDepartures.Sample"/>): its payload's presence (a
    /// dynamic body with participating material), whether its centre of mass is inside the region, and its speed and spin relative to
    /// the frame body. A departure ends there, never in the chamber's occupancy.</summary>
    private void SampleDepartures(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, float dt)
    {
        for (var index = 0; index < layout.ChamberRegions; index++)
        {
            if (!_chamberDepartures.TryPayload(index, out var payload)) continue;
            var row = world.Slice(layout.ChamberRegionOffset(index), PhysicsGpuAbi.ChamberRegionBytes);
            var frame = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.ChamberFrameOffset)];
            if (!_allBodies.TryGetValue((int)payload, out var body) || body.Motion != RigidMotionKind.Dynamic || !body.HasParticipatingMaterial)
            {
                _chamberDepartures.Sample(index, false, false, 0f, 0f, dt);
                continue;
            }
            var region = ChamberShape(row, frame);
            var offset = body.CentreOfMass - region.Position;
            var axial = Vector3.Dot(offset, region.U1);
            var inside = MathF.Abs(axial) <= region.Hy && (offset - axial * region.U1).Length() <= region.Radius;
            var carrier = frame.LinearVelocity + Vector3.Cross(frame.AngularVelocity, body.CentreOfMass - frame.CentreOfMass);
            _chamberDepartures.Sample(index, true, inside, (body.LinearVelocity - carrier).Length(),
                (body.AngularVelocity - frame.AngularVelocity).Length(), dt);
        }
    }

    /// <summary>The admission of the substep's requests at the head of L2S (Physics Core §4 step 1 and §5.5, finite-work actuator),
    /// after the substep's payers open and before the airflow step: each region's <see cref="ChamberSample"/> at substep start, each
    /// request with its seated payload's exit clearance, admitted by <see cref="FiniteWorkAdmission.Admit"/>, which reserves each fired
    /// request's full shot; each actuator's typed result and payload are written, its debit at L8. Its rows join L4's table in
    /// <see cref="AddFiniteWorkRows"/>.</summary>
    private void AdmitFiniteWork(Span<byte> world, PhysicsWorldLayout layout)
    {
        _finiteWorkRequests.Clear();
        if (_rowTickSubstep != 0 || _finiteWorkSlots.Count == 0) return;
        var samples = Scratch(ref _chamberSamples, layout.ChamberRegions);
        for (var index = 0; index < layout.ChamberRegions; index++)
        {
            var row = world.Slice(layout.ChamberRegionOffset(index), PhysicsGpuAbi.ChamberRegionBytes);
            var frame = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.ChamberFrameOffset)];
            var region = ChamberShape(row, frame);
            var occupant = ReadU32(row, PhysicsGpuAbi.ChamberCandidateOffset);
            var phase = _chamberPhases[index];
            var payload = phase is ChamberPhase.Loading or ChamberPhase.Seated ? _allBodies[(int)occupant] : null;
            samples[index] = new(phase, occupant, payload?.CentreOfMass ?? Vector3.Zero, (uint)frame.BodySlot,
                BodyEntries.IsDynamic(frame), frame.CentreOfMass, region.U1,
                payload is null ? 0f : Vector3.Dot(payload.LinearVelocity - frame.LinearVelocity -
                    Vector3.Cross(frame.AngularVelocity, payload.CentreOfMass - frame.CentreOfMass), region.U1));
        }
        foreach (var slot in _finiteWorkSlots)
        {
            var actuator = world.Slice(layout.FiniteWorkActuatorOffset(slot), PhysicsGpuAbi.FiniteWorkActuatorBytes);
            var region = (int)ReadU32(actuator, PhysicsGpuAbi.ActuatorRegionOffset);
            _finiteWorkRequests.Add(new((uint)slot, 0, region, (int)ReadU32(actuator, PhysicsGpuAbi.ActuatorStoreOffset),
                ReadF32(actuator, PhysicsGpuAbi.ActuatorSpeedOffset), ExitClearance(world, layout, region, samples[region],
                    ReadF32(actuator, PhysicsGpuAbi.ActuatorPaddingDistanceOffset))));
        }
        var results = Scratch(ref _finiteWorkResults, _finiteWorkRequests.Count);
        var shots = Scratch(ref _finiteWorkShots, _finiteWorkRequests.Count);
        FiniteWorkAdmission.Admit(_ledgerPayers, _chamberDepartures, samples, CollectionsMarshal.AsSpan(_finiteWorkRequests), results,
            shots);
        for (var i = 0; i < _finiteWorkRequests.Count; i++)
        {
            var request = _finiteWorkRequests[i];
            var actuator = world.Slice(layout.FiniteWorkActuatorOffset((int)request.Actuator), PhysicsGpuAbi.FiniteWorkActuatorBytes);
            WriteU32(actuator, PhysicsGpuAbi.ActuatorResultOffset, (uint)results[i] + 1u);
            WriteU32(actuator, PhysicsGpuAbi.ActuatorPayloadOffset, samples[request.Region].Occupant);
            WriteF32(actuator, PhysicsGpuAbi.ActuatorDebitOffset, 0f);
        }
        _finiteWorkSlots.Clear();
    }

    /// <summary>L4: the release rows of the requests this substep admitted (<see cref="AdmitFiniteWork"/>) join the assembled table.</summary>
    private void AddFiniteWorkRows()
    {
        var count = _finiteWorkRequests.Count;
        FiniteWorkAdmission.AddRows(_rowTable, _chamberSamples, CollectionsMarshal.AsSpan(_finiteWorkRequests),
            _finiteWorkResults.AsSpan(0, count), _finiteWorkShots.AsSpan(0, count));
    }

    /// <summary>A seated payload's exit sweep, padded by its actuator's padding; not applicable to a region holding no seated payload.</summary>
    private FiniteWorkClearance ExitClearance(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, int region, in ChamberSample sample,
        float padding)
    {
        if (sample.Phase != ChamberPhase.Seated) return FiniteWorkClearance.NotApplicable;
        var row = world.Slice(layout.ChamberRegionOffset(region), PhysicsGpuAbi.ChamberRegionBytes);
        var frame = _allBodies[(int)sample.Frame];
        return PayloadExitClearance(_allBodies[(int)sample.Occupant], frame, ChamberShape(row, frame), padding) switch
        {
            MaterialQueryResult.Clear => FiniteWorkClearance.Clear,
            MaterialQueryResult.Intersecting => FiniteWorkClearance.Obstructed,
            MaterialQueryResult.Unresolved => FiniteWorkClearance.GeometryUnresolved,
            _ => throw new InvalidOperationException("Undefined material query result.")
        };
    }

    /// <summary>L8: each fired release's actuator, its occurrence count and its last debit, its release row's debit.</summary>
    private void CommitFiniteWorkReleases(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var r = 0; r < _rowTable.Count; r++)
        {
            if (_rowTable.Key[r].Family != RowFamily.FiniteWorkActuatorRelease) continue;
            var actuator = world.Slice(layout.FiniteWorkActuatorOffset((int)_rowTable.Key[r].Source), PhysicsGpuAbi.FiniteWorkActuatorBytes);
            WriteF32(actuator, PhysicsGpuAbi.ActuatorDebitOffset, _rowBudgets.RowDebits[r]);
            WriteU32(actuator, PhysicsGpuAbi.ActuatorCountOffset, checked(ReadU32(actuator, PhysicsGpuAbi.ActuatorCountOffset) + 1u));
        }
    }
}
