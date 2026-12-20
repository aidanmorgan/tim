using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A massless box exposure in the coordinate's inherited support frame, with material moving on BodyB.</summary>
public readonly record struct ClippedExtrusionDeclaration(PrismaticConstraintId Coordinate, GpuBodyId MaterialBody,
    GpuBodyId ClippingBody, float Cut, float DistalOffset, Vector2 HalfExtents)
{
    /// <summary>The identities and the cross-section: each half-extent at least the half-extent floor
    /// <see cref="ColliderDeclaration.MinimumHalfExtent"/> (refused below it with its typed reason) and at most 16 m.</summary>
    public void Validate()
    {
        if (Coordinate.Value == 0 || MaterialBody.Value == 0 || ClippingBody.Value == 0 || MaterialBody == ClippingBody ||
            !float.IsFinite(Cut) || !float.IsFinite(DistalOffset) || MathF.Abs(Cut) > 16f || MathF.Abs(DistalOffset) > 16f ||
            !float.IsFinite(HalfExtents.X) || !float.IsFinite(HalfExtents.Y) || HalfExtents.X > 16f || HalfExtents.Y > 16f)
            throw new ArgumentException("Invalid clipped extrusion declaration.");
        if (HalfExtents.X < ColliderDeclaration.MinimumHalfExtent || HalfExtents.Y < ColliderDeclaration.MinimumHalfExtent)
            throw new Abstractions.AdmissionRefusedException(Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor);
    }

    /// <summary>The one exposure rule over the coordinate travel [<paramref name="lower"/>, <paramref name="upper"/>], for a compiled
    /// declaration and a package's descriptor alike: the remaining thickness DistalOffset + coordinate − Cut is at least the wall floor
    /// <see cref="ColliderDeclaration.MinimumWall"/> at the lower end (refused below it with its typed reason) and at most 32 m at the
    /// upper end.</summary>
    public void Validate(float lower, float upper)
    {
        Validate();
        if (!float.IsFinite(lower) || !float.IsFinite(upper) || DistalOffset + upper - Cut > 32f)
            throw new ArgumentException("Clipped extrusion requires a finite travel and a bounded exposure.");
        if (DistalOffset + lower - Cut < ColliderDeclaration.MinimumWall)
            throw new Abstractions.AdmissionRefusedException(Abstractions.AdmissionRefusal.ExtrusionRemainingThicknessBelowFloor);
    }

    public void Validate(PrismaticConstraintDeclaration coordinate)
    {
        if (coordinate.Id != Coordinate || coordinate.BodyA != ClippingBody || coordinate.BodyB != MaterialBody)
            throw new ArgumentException("Clipped extrusion requires exact prismatic endpoints.");
        Validate(coordinate.Lower, coordinate.Upper);
    }

    public void ValidateCollider(ColliderDeclaration collider, PrismaticConstraintDeclaration coordinate)
    {
        Validate(coordinate);
        var local = Bounds(0f);
        var expectedCentre = coordinate.FrameB.Position + Vector3.Transform(local.Centre, coordinate.FrameB.Rotation);
        var pose = collider.Pose;
        var centre = new Vector3(pose.Translation.X, pose.Translation.Y, pose.Translation.Z);
        var rotation = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W);
        var half = new Vector3(collider.HalfExtents.X, collider.HalfExtents.Y, collider.HalfExtents.Z);
        if (collider.Shape != ColliderShapeKind.Box || collider.Body != MaterialBody ||
            Vector3.Distance(centre, expectedCentre) > 1e-4f || Vector3.Distance(half, local.HalfExtents) > 1e-4f ||
            MathF.Abs(Quaternion.Dot(rotation, coordinate.FrameB.Rotation)) < 1f - 1e-4f)
            throw new ArgumentException("Clipped extrusion collider has an independent frame or cross-section.");
    }

    public (Vector3 Centre, Vector3 HalfExtents) Bounds(float coordinate)
    {
        var end = DistalOffset + coordinate;
        return (new(0f, (Cut + end) * .5f, 0f), new(HalfExtents.X, (end - Cut) * .5f, HalfExtents.Y));
    }
}
