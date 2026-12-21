using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A baked collider admitted into the runtime's physical lanes.</summary>
public readonly record struct ExtractedCollider(
    ColliderShapeKind ShapeKind,
    RigidLocalPose LocalPose,
    float Radius,
    MetreVector HalfExtents)
{
    public CollisionParticipation Participation { get; init; } = CollisionParticipation.Enabled;
    public float StressConcentration { get; init; } = 1f;

    /// <summary>The one mapping from a package's collider descriptor to the declaration's lanes (<see cref="ColliderDeclaration"/>):
    /// a sphere's and a cylinder's radius come from the descriptor's half-extent X, a cylinder keeps only its half-width Y, a box its
    /// three half-extents, and the hollow kinds carry the descriptor's radius and half-extents unchanged. Used by scene compile,
    /// placement and bundle validation, so each reads the same lanes.</summary>
    public static ExtractedCollider Admit(CuriousContraptions.Abstractions.ColliderDescriptor descriptor)
    {
        if (!ClosedSet.IsDefined(descriptor.Participation)) throw new ArgumentException("Undefined collider participation.");
        ColliderDeclaration.ValidateStressConcentration(descriptor.StressConcentration);
        var lanes = ColliderShapeRows.Declared(descriptor.ShapeKind).Admit(descriptor);
        var p = descriptor.Offset;
        var q = descriptor.Rotation;
        return new(lanes.Shape, new(new(p.X, p.Y, p.Z), new(q.X, q.Y, q.Z, q.W)), lanes.Radius, lanes.HalfExtents)
            { Participation = descriptor.Participation, StressConcentration = descriptor.StressConcentration };
    }

    /// <summary>Refuses this collider's dimensions below their floors with the declaration's own typed rule
    /// (<see cref="ColliderDeclaration.ValidateDimensions"/>, Physics Core §3.1, Thinnest Admitted Solid).</summary>
    public void ValidateDimensions() => ColliderDeclaration.ValidateDimensions(ShapeKind, Radius, HalfExtents);
}
