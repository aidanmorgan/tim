using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A physics collider kind's declaration row (S6f, owner decision 24h): its one dimension rule
/// (<see cref="ColliderDeclaration.ValidateDimensions"/>).</summary>
public sealed record PhysicsShapeRow(ColliderShapeKind Kind, Action<float, MetreVector> ValidateDimensions);

/// <summary>A baked collider's admitted physics kind and declaration lanes.</summary>
public readonly record struct AdmittedLanes(ColliderShapeKind Shape, float Radius, MetreVector HalfExtents);

/// <summary>A package collider kind's row: whether it is a true hollow kind and its mapping to the declaration's kind and lanes, or its
/// refusal for a kind the runtime does not admit (<see cref="ExtractedCollider.Admit"/>).</summary>
public sealed record DeclaredShapeRow(CuriousContraptions.Abstractions.ColliderShapeKind Kind, bool Hollow,
    Func<ColliderDescriptor, AdmittedLanes> Admit);

/// <summary>The collider shape tables of the declaration layer: one row per physics kind and one per package kind, indexed by the enum
/// value. An undefined value is refused.</summary>
public static class ColliderShapeRows
{
    private static readonly PhysicsShapeRow[] PhysicsRows =
    [
        new(ColliderShapeKind.Sphere, ColliderDeclaration.ValidateSphere),
        new(ColliderShapeKind.Box, ColliderDeclaration.ValidateBox),
        new(ColliderShapeKind.Plane, ColliderDeclaration.ValidatePlane),
        new(ColliderShapeKind.Cylinder, ColliderDeclaration.ValidateCylinder),
        new(ColliderShapeKind.Tube, ColliderDeclaration.ValidateTube),
        new(ColliderShapeKind.Torus, ColliderDeclaration.ValidateTorus),
        new(ColliderShapeKind.Frustum, ColliderDeclaration.ValidateFrustum)
    ];

    private static readonly DeclaredShapeRow[] DeclaredRows =
    [
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, false, AdmitSphere),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Box, false, AdmitBox),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Plane, false, Refuse),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Cylinder, false, AdmitCylinder),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Capsule, false, Refuse),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Mesh, false, Refuse),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Tube, true, d => AdmitHollow(ColliderShapeKind.Tube, d)),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Torus, true, d => AdmitHollow(ColliderShapeKind.Torus, d)),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Frustum, true, d => AdmitHollow(ColliderShapeKind.Frustum, d))
    ];

    /// <summary>The physics kind's row; an undefined value is refused as an unsupported shape.</summary>
    public static PhysicsShapeRow Physics(ColliderShapeKind kind) =>
        (uint)kind < (uint)PhysicsRows.Length ? PhysicsRows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The package kind's row; an undefined value is refused as an unsupported baked shape.</summary>
    public static DeclaredShapeRow Declared(CuriousContraptions.Abstractions.ColliderShapeKind kind) =>
        (uint)kind < (uint)DeclaredRows.Length ? DeclaredRows[(int)kind] : throw new ArgumentException("Unsupported baked collider shape.");

    private static AdmittedLanes AdmitSphere(ColliderDescriptor d) => new(ColliderShapeKind.Sphere, d.HalfExtents.X, default);

    private static AdmittedLanes AdmitBox(ColliderDescriptor d) =>
        new(ColliderShapeKind.Box, 0f, new(d.HalfExtents.X, d.HalfExtents.Y, d.HalfExtents.Z));

    /// <summary>A baked cylinder is (r, h, r) about its local +Y axis; unequal radial lanes are no cylinder (as a sphere is uniform).</summary>
    private static AdmittedLanes AdmitCylinder(ColliderDescriptor d)
    {
        var h = d.HalfExtents;
        if (!(h.X == h.Z)) throw new ArgumentException("A baked cylinder's radial half-extents must be equal.");
        return new(ColliderShapeKind.Cylinder, h.X, new(0f, h.Y, 0f));
    }

    /// <summary>The hollow kinds carry their lanes unchanged: the descriptor's radius and half-extents are the declaration's.</summary>
    private static AdmittedLanes AdmitHollow(ColliderShapeKind kind, ColliderDescriptor d) =>
        new(kind, d.Radius, new(d.HalfExtents.X, d.HalfExtents.Y, d.HalfExtents.Z));

    private static AdmittedLanes Refuse(ColliderDescriptor d) => throw new ArgumentException("Unsupported baked collider shape.");
}
