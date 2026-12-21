using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public readonly record struct GpuPassageSensorId(ulong Value);
public readonly record struct PassageSequence(ulong Value);

/// <summary>A passage aperture (Sensors §3, ENGINE-SENSOR-VOLUMES D12–D15): a disc of <see cref="Radius"/> at <see cref="Pose"/> in
/// its frame body's coordinates, crossed along the pose's +x axis. A body arms upstream of the rearm clearance plus its own reach and
/// counts a crossing whose frame-local speed reaches <see cref="MinimumCrossingSpeed"/> (0 counts every forward crossing). The frame
/// may be any admitted body, static or dynamic (D11).</summary>
public readonly record struct PassageSensorDeclaration(
    GpuPassageSensorId Id,
    GpuBodyId Frame,
    RigidLocalPose Pose,
    Metres Radius,
    Metres RearmClearance,
    LinearSpeed MinimumCrossingSpeed)
{
    public void Validate()
    {
        if (Id.Value == 0 || Frame.Value == 0) throw new ArgumentException("Invalid passage sensor identity.");
        Pose.Validate();
        PhysicsDeclarationBounds.Range(Radius.Value, 0.01f, 10f);
        PhysicsDeclarationBounds.Range(RearmClearance.Value, 0.001f, 10f);
        if (!float.IsFinite(MinimumCrossingSpeed.Value)) throw new AdmissionRefusedException(AdmissionRefusal.NonFinitePassageMinimumSpeed);
        if (MinimumCrossingSpeed.Value < 0f || MinimumCrossingSpeed.Value > LinearVelocity.MaximumSpeed)
            throw new AdmissionRefusedException(AdmissionRefusal.PassageMinimumSpeedOutsideRange);
    }
}

public enum PassageSensorPhase : uint { Unarmed, Armed, Fired }

public readonly record struct PassageSensorRead(
    GpuPassageSensorId Id,
    GpuBodyId Frame,
    GpuBodyId Body,
    GpuColliderId Collider,
    PassageSensorPhase Phase,
    uint EventOrdinal,
    float EventPhase,
    LinearSpeed Speed,
    PassageSequence Sequence)
{
    /// <summary>The order of crossings across apertures: by time, then by body.</summary>
    public static int CompareCrossings(PassageSensorRead first, PassageSensorRead second) =>
        CompareCrossings(new(first.EventOrdinal, first.EventPhase), first.Body, new(second.EventOrdinal, second.EventPhase), second.Body);

    /// <summary>The order of one aperture's crossings, which its sequence follows: by time, then body, then collider.</summary>
    public static int CompareWithinAperture(ActivationTime firstTime, GpuBodyId firstBody, GpuColliderId firstCollider,
        ActivationTime secondTime, GpuBodyId secondBody, GpuColliderId secondCollider)
    {
        var order = CompareCrossings(firstTime, firstBody, secondTime, secondBody);
        return order != 0 ? order : firstCollider.Value.CompareTo(secondCollider.Value);
    }

    private static int CompareCrossings(ActivationTime firstTime, GpuBodyId firstBody, ActivationTime secondTime, GpuBodyId secondBody)
    {
        var time = firstTime.CompareTo(secondTime);
        return time != 0 ? time : firstBody.Value.CompareTo(secondBody.Value);
    }
}

public readonly record struct PassagePairKey(GpuPassageSensorId Sensor, GpuBodyId Body);
public readonly record struct PassageBodyState(GpuPassageSensorId Sensor, GpuBodyId Body,
    PassageSensorPhase Phase, ulong PassedCount);
