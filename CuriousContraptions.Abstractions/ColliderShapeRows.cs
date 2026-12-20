using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A physics collider kind's declaration row (S6f, owner decision 24h): its one dimension rule
/// (<see cref="ColliderDeclaration.ValidateDimensions"/>).</summary>
internal sealed record PhysicsShapeRow(ColliderShapeKind Kind, Action<float, MetreVector> ValidateDimensions);

/// <summary>A baked collider's admitted physics kind and declaration lanes.</summary>
internal readonly record struct AdmittedLanes(ColliderShapeKind Shape, float Radius, MetreVector HalfExtents);

/// <summary>A package collider kind's row: whether it is a true hollow kind and its mapping to the declaration's lanes, or its refusal
/// for a kind no package may declare (<see cref="ExtractedCollider.Admit"/>).</summary>
internal sealed record DeclaredShapeRow(ColliderShapeKind Kind, bool Hollow, Func<ColliderDescriptor, AdmittedLanes> Admit);

/// <summary>The collider shape tables of the declaration layer, both over the one <see cref="ColliderShapeKind"/>: one physics row and
/// one package row per kind, indexed by the enum value and checked against each row's own kind when built. A hollow kind keeps its lanes
/// unchanged: one helper sets both. An undefined value is refused.</summary>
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
        new(ColliderShapeKind.Sphere, false, AdmitSphere),
        new(ColliderShapeKind.Box, false, AdmitBox),
        new(ColliderShapeKind.Plane, false, Refuse),
        new(ColliderShapeKind.Cylinder, false, AdmitCylinder),
        HollowRow(ColliderShapeKind.Tube),
        HollowRow(ColliderShapeKind.Torus),
        HollowRow(ColliderShapeKind.Frustum)
    ], row => (int)row.Kind);

    /// <summary>The physics kind's row; an undefined value is refused as an unsupported shape.</summary>
    public static PhysicsShapeRow Physics(ColliderShapeKind kind) =>
        (uint)kind < (uint)PhysicsRows.Length ? PhysicsRows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The package kind's row; an undefined value is refused as an unsupported baked shape.</summary>
    public static DeclaredShapeRow Declared(ColliderShapeKind kind) =>
        (uint)kind < (uint)DeclaredRows.Length ? DeclaredRows[(int)kind] : throw new ArgumentException("Unsupported baked collider shape.");

    /// <summary>A table whose row at each index carries that index as its kind; a misplaced row fails the table's construction.</summary>
    private static T[] Keyed<T>(T[] rows, Func<T, int> kind)
    {
        for (var i = 0; i < rows.Length; i++)
            if (kind(rows[i]) != i) throw new InvalidOperationException($"Collider shape row {i} declares kind {kind(rows[i])}.");
        return rows;
    }

    private static DeclaredShapeRow HollowRow(ColliderShapeKind kind) => new(kind, true, d => AdmitHollow(kind, d));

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
