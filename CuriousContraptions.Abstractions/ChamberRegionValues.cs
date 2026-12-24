using System;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public readonly record struct ChamberRegionId(ulong Value);
public readonly record struct LocalChamberRegionId(uint Value);
public enum ChamberPhase : byte { Empty, Loading, Seated, Ambiguous, Departing, GeometryUnresolved }

/// <summary>A finite box or cylinder query in an exact body frame (ENGINE-CAPABILITY-INSTANCES D14). <see cref="HalfExtents"/> follow the
/// collider convention: a box's half sizes, a cylinder's (r, h, r) about local +Y. A seated payload leaves through <see cref="Exit"/>, a
/// face of the region frame, and both of its support widths across the exit's two transverse axes must qualify.</summary>
public readonly record struct ChamberRegionDescriptor(LocalChamberRegionId Id, PackageBodyIndex Frame,
    BodyColliderIndex ParticipationCollider, Vector3 Position, Quaternion Rotation, ColliderShapeKind Shape, Vector3 HalfExtents,
    BoxFace Exit, float MinimumWidth, float MaximumWidth, float ContainmentAllowance, float MaximumRelativeSpeed,
    SensorParticipation Participation = SensorParticipation.Enabled, TargetSelector Target = default);

public readonly record struct ChamberRegionDeclaration(ChamberRegionId Id, GpuBodyId Frame,
    GpuColliderId ParticipationCollider, BodyTargetSet Targets, RigidLocalPose Pose, ColliderShapeKind Shape, MetreVector HalfExtents,
    BoxFace Exit, float MinimumWidth, float MaximumWidth, float ContainmentAllowance, float MaximumRelativeSpeed,
    SensorParticipation Participation)
{
    /// <summary>The region shape rule (D14), one for every boundary: a box or a cylinder, each half-extent within 1/1024–16 m, a
    /// cylinder round about its axis (X = Z) and leaving through one of its end faces (±Y).</summary>
    public static void ValidateShape(ColliderShapeKind shape, float x, float y, float z, BoxFace exit)
    {
        if (!ClosedSet.IsDefined(exit)) throw new ArgumentException("Undefined chamber exit face.");
        if (shape is not (ColliderShapeKind.Box or ColliderShapeKind.Cylinder))
            throw new ArgumentException("A chamber region is a box or a cylinder.");
        PhysicsDeclarationBounds.Range(x, 1f / 1024f, 16f);
        PhysicsDeclarationBounds.Range(y, 1f / 1024f, 16f);
        PhysicsDeclarationBounds.Range(z, 1f / 1024f, 16f);
        if (shape == ColliderShapeKind.Cylinder && (x != z || exit is not (BoxFace.PositiveY or BoxFace.NegativeY)))
            throw new ArgumentException("A cylindrical chamber region is round about its axis and leaves through an end face.");
    }

    public void Validate()
    {
        if (Id.Value == 0 || Frame.Value == 0 || ParticipationCollider.Value == 0 || Targets.Body == Frame || !ClosedSet.IsDefined(Participation))
            throw new ArgumentException("Invalid chamber region identity or participation.");
        Targets.Validate(); Pose.Validate();
        ValidateShape(Shape, HalfExtents.X, HalfExtents.Y, HalfExtents.Z, Exit);
        if (!float.IsFinite(MinimumWidth) || !float.IsFinite(MaximumWidth) || MinimumWidth < 0f || MaximumWidth < MinimumWidth ||
            !float.IsFinite(ContainmentAllowance) || ContainmentAllowance < 0f)
            throw new ArgumentException("Invalid chamber size admission.");
        new ContactSpeed(MaximumRelativeSpeed).Validate(LinearVelocity.MaximumSpeed);
    }
}

/// <summary>One region owns departure until that actual body fully exits; every actuator sharing the region observes Busy.</summary>
public readonly record struct ChamberRegionRead(ChamberRegionId Id, GpuBodyId Frame, ChamberPhase Phase,
    uint Occupancy, GpuBodyId Candidate, GpuBodyId Departing)
{
    public void Validate()
    {
        if (Id.Value == 0 || Frame.Value == 0 || !ClosedSet.IsDefined(Phase) || Candidate == Frame || Departing == Frame ||
            (Occupancy == 1) != (Candidate.Value != 0) ||
            (Phase == ChamberPhase.Empty && Occupancy != 0) ||
            (Phase is ChamberPhase.Loading or ChamberPhase.Seated && Occupancy != 1) ||
            (Phase == ChamberPhase.Ambiguous && Occupancy < 2) ||
            (Phase == ChamberPhase.Departing && Departing.Value == 0) ||
            // Departing overrides the sampled phase while the departure lasts (Physics Core §5.5), whatever the occupancy: an
            // unresolved or disabled sample commits Departing with occupancy 0.
            (Phase != ChamberPhase.Departing && Departing.Value != 0) ||
            (Phase == ChamberPhase.GeometryUnresolved && (Occupancy != 0 || Candidate.Value != 0)))
            throw new ArgumentException("Invalid committed chamber region state.");
    }
}
