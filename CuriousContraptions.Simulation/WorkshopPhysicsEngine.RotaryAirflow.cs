using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private sealed class RotaryCapture
    {
        public SimBody Frame = null!;
        public SimRevoluteJoint Joint = null!;
        public readonly SimConstraintCoordinate Coordinate = new();
        public float PitchLimit, Response, CutIn, MaximumRate;
        public readonly List<AirflowBranch> Branches = [];
    }
    private readonly List<RotaryCapture> _rotaryCapturePool = [];
    private readonly List<RotaryCapture> _rotaryCaptures = [];

    private void GatherRotaryCaptures(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        _rotaryCaptures.Clear();
        for (var i = 0; i < layout.RotaryAirflowCaptures; i++)
        {
            if (i == _rotaryCapturePool.Count) _rotaryCapturePool.Add(new());
            var capture = _rotaryCapturePool[i];
            var row = world.Slice(layout.RotaryAirflowCaptureOffset(i), PhysicsGpuAbi.RotaryAirflowCaptureBytes);
            capture.Frame = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowFrameOffset)];
            capture.Joint = _revoluteJoints[(int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowCoordinateOffset)];
            capture.Coordinate.Bind(capture.Joint); capture.Coordinate.Prepare();
            capture.PitchLimit = ReadF32(row, PhysicsGpuAbi.RotaryAirflowPitchOffset);
            capture.Response = ReadF32(row, PhysicsGpuAbi.RotaryAirflowResponseOffset);
            capture.CutIn = ReadF32(row, PhysicsGpuAbi.RotaryAirflowCutInOffset);
            capture.MaximumRate = ReadF32(row, PhysicsGpuAbi.RotaryAirflowMaximumRateOffset);
            capture.Branches.Clear();
            _rotaryCaptures.Add(capture);
        }
    }

    /// <summary>The source's rotary capture samples inside its jet, captures in row order (a declared-row loop: captures are rows, not
    /// bodies), each with its line-of-sight segment for the source's batched cast.</summary>
    private void GatherRotarySamples(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, ReadOnlySpan<byte> sourceRow, Vector3 origin,
        Vector3 axis)
    {
        var reach = ReadF32(sourceRow, PhysicsGpuAbi.AirflowReachOffset);
        var outlet = ReadF32(sourceRow, PhysicsGpuAbi.AirflowOutletRadiusOffset);
        var terminal = ReadF32(sourceRow, PhysicsGpuAbi.AirflowTerminalRadiusOffset);
        for (var i = 0; i < _rotaryCaptures.Count; i++)
        {
            var capture = _rotaryCaptures[i];
            var row = world.Slice(layout.RotaryAirflowCaptureOffset(i), PhysicsGpuAbi.RotaryAirflowCaptureBytes);
            var first = (int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowSampleStartOffset);
            var count = (int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowSampleCountOffset);
            for (var sample = 0; sample < count; sample++)
            {
                var offset = layout.AirflowSampleOffset(first + sample);
                var point = capture.Frame.Position + Vector3.Transform(ReadVector(world, offset), capture.Frame.Rotation);
                if (ConicalAirflow.Contains(point - origin, axis, reach, outlet, terminal))
                    AddAirflowSample(new(-1, i, offset, point), origin, axis);
            }
        }
    }

    /// <summary>The branch of a rotary capture sample whose line of sight is clear: its requested impulse on the capture's frame, its
    /// conductance and its alignment with the capture's coordinate.</summary>
    private void AddRotaryBranch(ReadOnlySpan<byte> world, ReadOnlySpan<byte> sourceRow, int source, SimBody nozzle, AirflowSampleHit hit,
        Vector3 axis, float flow, float pressure, float seconds)
    {
        var capture = _rotaryCaptures[hit.Capture];
        var velocity = ConicalAirflow.RelativeSpeed(hit.Point, axis, capture.Frame.CentreOfMass,
            capture.Frame.LinearVelocity, capture.Frame.AngularVelocity,
            nozzle.CentreOfMass, nozzle.LinearVelocity, nozzle.AngularVelocity);
        var force = ReadF32(sourceRow, PhysicsGpuAbi.AirflowForceOffset);
        var share = ReadF32(world, hit.SampleOffset + 12);
        var conductance = force * share * pressure / flow;
        var impulse = ConicalAirflow.Impulse(force, flow, velocity, share, pressure, seconds);
        if (!(impulse > 0)) return;
        var branch = AddAirflowBranch(source, nozzle, capture.Frame, hit.Point, axis, flow, impulse);
        branch.RelativeVelocity = velocity; branch.Conductance = conductance; branch.Capture = hit.Capture;
        branch.Alignment = Math.Clamp(Vector3.Dot(axis, capture.Coordinate.Row.Ab), -1, 1);
        branch.PrepareRow(0, capture.Coordinate);
        capture.Branches.Add(branch);
    }
}
