using System;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>A hinge's relative axial spin (rad/s): (ω_B − ω_A) along its axis, the base frame's z axis, the rate of its drive and
    /// friction rows.</summary>
    private static float RevoluteRate(SimRevoluteJoint joint) =>
        Vector3.Dot(Vector3.Transform(Vector3.UnitZ, Quaternion.Multiply(joint.A.Rotation, joint.Qa)),
            joint.B.AngularVelocity - joint.A.AngularVelocity);

    private void CommitCoordinateTravel(Span<byte> world, PhysicsWorldLayout layout, float seconds, uint ordinal)
    {
        for (var i = 0; i < layout.CoordinateTravelObservers; i++)
        {
            var row = world.Slice(layout.CoordinateTravelOffset(i), PhysicsGpuAbi.CoordinateTravelBytes);
            if ((CoordinateTravelPhase)ReadU32(row, PhysicsGpuAbi.CoordinateTravelPhaseOffset) == CoordinateTravelPhase.Reached) continue;
            var joint = _revoluteJoints[(int)ReadU32(row, PhysicsGpuAbi.CoordinateTravelCoordinateOffset)];
            var rate = RevoluteRate(joint);
            var threshold = ReadF32(row, PhysicsGpuAbi.CoordinateTravelThresholdOffset);
            var travel = MathF.Min(threshold, ReadF32(row, PhysicsGpuAbi.CoordinateTravelAccumulatedOffset) + MathF.Abs(rate * seconds));
            WriteF32(row, PhysicsGpuAbi.CoordinateTravelAccumulatedOffset, travel);
            if (travel < threshold) continue;
            WriteU32(row, PhysicsGpuAbi.CoordinateTravelPhaseOffset, (uint)CoordinateTravelPhase.Reached);
            WriteU32(row, PhysicsGpuAbi.CoordinateTravelOrdinalOffset, ordinal);
        }
    }
}
