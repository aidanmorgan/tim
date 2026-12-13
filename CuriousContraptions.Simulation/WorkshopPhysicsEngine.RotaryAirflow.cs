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

    private void GatherRotaryBranches(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, ReadOnlySpan<byte> sourceRow,
        int source, SimBody nozzle, Vector3 origin, Vector3 axis, float flow, float pressure, float seconds)
    {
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
                if (!ConicalAirflow.Contains(point - origin, axis, ReadF32(sourceRow, PhysicsGpuAbi.AirflowReachOffset),
                        ReadF32(sourceRow, PhysicsGpuAbi.AirflowRadiusOffset)) ||
                    !AirflowLineClear(world, layout, sourceRow, -1,
                        point - axis * Vector3.Dot(point - origin, axis), point,
                        (int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowExclusionStartOffset),
                        (int)ReadU32(row, PhysicsGpuAbi.RotaryAirflowExclusionCountOffset))) continue;
                var velocity = ConicalAirflow.RelativeSpeed(point, axis, capture.Frame.CentreOfMass,
                    capture.Frame.LinearVelocity, capture.Frame.AngularVelocity,
                    nozzle.CentreOfMass, nozzle.LinearVelocity, nozzle.AngularVelocity);
                var force = ReadF32(sourceRow, PhysicsGpuAbi.AirflowForceOffset);
                var share = ReadF32(world, offset + 12);
                var conductance = force * share * pressure / flow;
                var impulse = ConicalAirflow.Impulse(force, flow, velocity, share, pressure, seconds);
                if (!(impulse > 0)) continue;
                var branch = AddAirflowBranch(source, nozzle, capture.Frame, point, axis, flow, impulse);
                branch.RelativeVelocity = velocity; branch.Conductance = conductance; branch.Capture = i;
                branch.Alignment = Math.Clamp(Vector3.Dot(axis, capture.Coordinate.Row.Ab), -1, 1);
                branch.PrepareRow(0, capture.Coordinate);
                capture.Branches.Add(branch);
            }
        }
    }
}
