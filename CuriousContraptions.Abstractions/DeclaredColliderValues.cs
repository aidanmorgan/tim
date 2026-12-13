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

    /// <summary>The one mapping from a package's collider descriptor to the declaration's lanes (<see cref="ColliderDeclaration"/>):
    /// a sphere's and a cylinder's radius come from the descriptor's half-extent X, a cylinder keeps only its half-width Y, a box its
    /// three half-extents, and the hollow kinds carry the descriptor's radius and half-extents unchanged. Used by scene compile,
    /// placement and bundle validation, so each reads the same lanes.</summary>
    public static ExtractedCollider Admit(CuriousContraptions.Abstractions.ColliderDescriptor descriptor)
    {
        if (!Enum.IsDefined(descriptor.Participation)) throw new ArgumentException("Undefined collider participation.");
        var shape = descriptor.ShapeKind switch
        {
            CuriousContraptions.Abstractions.ColliderShapeKind.Box => ColliderShapeKind.Box,
            CuriousContraptions.Abstractions.ColliderShapeKind.Sphere => ColliderShapeKind.Sphere,
            CuriousContraptions.Abstractions.ColliderShapeKind.Cylinder => ColliderShapeKind.Cylinder,
            CuriousContraptions.Abstractions.ColliderShapeKind.Tube => ColliderShapeKind.Tube,
            CuriousContraptions.Abstractions.ColliderShapeKind.Torus => ColliderShapeKind.Torus,
            CuriousContraptions.Abstractions.ColliderShapeKind.Frustum => ColliderShapeKind.Frustum,
            _ => throw new ArgumentException("Unsupported baked collider shape.")
        };
        var p = descriptor.Offset;
        var q = descriptor.Rotation;
        var h = descriptor.HalfExtents;
        // A baked cylinder is (r, h, r) about its local +Y axis; unequal radial lanes are no cylinder (as a sphere is uniform).
        if (shape == ColliderShapeKind.Cylinder && !(h.X == h.Z))
            throw new ArgumentException("A baked cylinder's radial half-extents must be equal.");
        // The hollow kinds carry their lanes unchanged: the descriptor's radius and half-extents are the declaration's.
        var hollow = shape is ColliderShapeKind.Tube or ColliderShapeKind.Torus or ColliderShapeKind.Frustum;
        return new(shape, new(new(p.X, p.Y, p.Z), new(q.X, q.Y, q.Z, q.W)),
            hollow ? descriptor.Radius : shape is ColliderShapeKind.Sphere or ColliderShapeKind.Cylinder ? h.X : 0f,
            shape switch
            {
                ColliderShapeKind.Box => new(h.X, h.Y, h.Z),
                ColliderShapeKind.Cylinder => new(0f, h.Y, 0f),
                ColliderShapeKind.Tube or ColliderShapeKind.Torus or ColliderShapeKind.Frustum => new(h.X, h.Y, h.Z),
                _ => default
            }) { Participation = descriptor.Participation };
    }

    /// <summary>Refuses this collider's dimensions below their floors with the declaration's own typed rule
    /// (<see cref="ColliderDeclaration.ValidateDimensions"/>, Physics Core §3.1, Thinnest Admitted Solid).</summary>
    public void ValidateDimensions() => ColliderDeclaration.ValidateDimensions(ShapeKind, Radius, HalfExtents);
}
