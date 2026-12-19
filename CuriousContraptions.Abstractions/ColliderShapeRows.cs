using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A physics collider kind's declaration row (S6f, owner decision 24h): its one dimension rule
/// (<see cref="ColliderDeclaration.ValidateDimensions"/>).</summary>
internal sealed record PhysicsShapeRow(ColliderShapeKind Kind, Action<float, MetreVector> ValidateDimensions);

/// <summary>A baked collider's admitted physics kind and declaration lanes.</summary>
internal readonly record struct AdmittedLanes(ColliderShapeKind Shape, float Radius, MetreVector HalfExtents);

/// <summary>A package collider kind's row: whether it is a true hollow kind and its mapping to the declaration's kind and lanes, or its
/// refusal for a kind the runtime does not admit (<see cref="ExtractedCollider.Admit"/>).</summary>
internal sealed record DeclaredShapeRow(CuriousContraptions.Abstractions.ColliderShapeKind Kind, bool Hollow,
    Func<ColliderDescriptor, AdmittedLanes> Admit);

/// <summary>The collider shape tables of the declaration layer: one row per physics kind and one per package kind, indexed by the enum
/// value and checked against each row's own kind when built. A hollow package kind is hollow because it admits to a hollow physics
/// kind with its lanes unchanged: one helper sets both. An undefined value is refused.</summary>
internal static class ColliderShapeRows
{
    private static readonly PhysicsShapeRow[] PhysicsRows = Keyed<PhysicsShapeRow>(
    [
        new(ColliderShapeKind.Sphere, ColliderDeclaration.ValidateSphere),
        new(ColliderShapeKind.Box, ColliderDeclaration.ValidateBox),
        new(ColliderShapeKind.Plane, ColliderDeclaration.ValidatePlane),
        new(ColliderShapeKind.Cylinder, ColliderDeclaration.ValidateCylinder),
        new(ColliderShapeKind.Tube, ColliderDeclaration.ValidateTube),
        new(ColliderShapeKind.Torus, ColliderDeclaration.ValidateTorus),
        new(ColliderShapeKind.Frustum, ColliderDeclaration.ValidateFrustum)
    ], row => (int)row.Kind);

    private static readonly DeclaredShapeRow[] DeclaredRows = Keyed<DeclaredShapeRow>(
    [
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, false, AdmitSphere),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Box, false, AdmitBox),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Plane, false, Refuse),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Cylinder, false, AdmitCylinder),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Capsule, false, Refuse),
        new(CuriousContraptions.Abstractions.ColliderShapeKind.Mesh, false, Refuse),
        HollowRow(CuriousContraptions.Abstractions.ColliderShapeKind.Tube, ColliderShapeKind.Tube),
        HollowRow(CuriousContraptions.Abstractions.ColliderShapeKind.Torus, ColliderShapeKind.Torus),
        HollowRow(CuriousContraptions.Abstractions.ColliderShapeKind.Frustum, ColliderShapeKind.Frustum)
    ], row => (int)row.Kind);

    /// <summary>The physics kind's row; an undefined value is refused as an unsupported shape.</summary>
    public static PhysicsShapeRow Physics(ColliderShapeKind kind) =>
        (uint)kind < (uint)PhysicsRows.Length ? PhysicsRows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The package kind's row; an undefined value is refused as an unsupported baked shape.</summary>
    public static DeclaredShapeRow Declared(CuriousContraptions.Abstractions.ColliderShapeKind kind) =>
        (uint)kind < (uint)DeclaredRows.Length ? DeclaredRows[(int)kind] : throw new ArgumentException("Unsupported baked collider shape.");

    /// <summary>A table whose row at each index carries that index as its kind; a misplaced row fails the table's construction.</summary>
    private static T[] Keyed<T>(T[] rows, Func<T, int> kind)
    {
        for (var i = 0; i < rows.Length; i++)
            if (kind(rows[i]) != i) throw new InvalidOperationException($"Collider shape row {i} declares kind {kind(rows[i])}.");
        return rows;
    }

    private static DeclaredShapeRow HollowRow(CuriousContraptions.Abstractions.ColliderShapeKind declared, ColliderShapeKind physics) =>
        new(declared, true, d => AdmitHollow(physics, d));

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
