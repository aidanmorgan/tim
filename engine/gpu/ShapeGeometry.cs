using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A tube's or frustum's meridian profile quadrilateral: its outer and inner radii at −h and +h.</summary>
internal readonly record struct ProfileQuad(float OuterBottom, float OuterTop, float InnerBottom, float InnerTop);

/// <summary>The support in direction d of a hollow solid's outer profile in one meridian half-plane (unit radial direction), a flat or
/// ruled extreme giving its point nearest the target.</summary>
internal delegate Vector3 MeridianSupportRule(in HollowSolid solid, Vector3 d, Vector3 meridianRadial, Vector3 target);

/// <summary>A hollow kind's profile row (engine-hollow-shapes): whether the profile is an annulus revolved over a sweep (the torus
/// family) or a quadrilateral revolved a full turn (its four radii from the lanes radius, X and Z); its surface patch count from the Z
/// lane; whether a patch is empty (a solid torus tube has no bore); and its outer meridian support.</summary>
internal sealed record HollowProfile(bool Annular, Func<float, float, float, ProfileQuad> Corners, Func<float, int> SurfaceCount,
    Func<int, float, bool> EmptyFace, MeridianSupportRule MeridianSupport);

internal delegate Vector2 SurfaceBoundsRule(HollowPartner shape, int face);
internal delegate Vector3 SurfacePatchRule(HollowPartner shape, int face, float u, float v);
internal delegate float SurfaceDistanceRule(HollowPartner shape, Vector3 point, out Vector3 surface, out Vector3 outward);
/// <summary>An exact containment decision in a cylindrical region of radius <c>limit</c>, or null when only the surface subdivision
/// decides.</summary>
internal delegate MaterialContainmentResult? ContainmentRule(HollowPartner region, HollowPartner shape, float limit);

/// <summary>One physics collider kind's geometry row (S6f, owner decision 24h): its hollow profile (null for a solid kind), its material
/// surface patches and their derivative bounds, its outer support, its exact cylindrical containment, its signed surface distance and
/// its containing-ball reach for passage sensing; and whether a contact on its round side rolls on its axis support (a solid
/// cylinder's side). A kind a column does not serve has a refusing function there.</summary>
internal sealed record ShapeGeometryRow(ColliderShapeKind Kind, HollowProfile? Profile, Func<HollowPartner, int> SurfaceCount,
    SurfaceBoundsRule DerivativeBounds, SurfacePatchRule SurfacePoint, Func<HollowPartner, Vector3, Vector3> Support,
    ContainmentRule Containment, SurfaceDistanceRule SurfaceDistance, Func<float, MetreVector, float> PassageReach,
    bool RoundSideOnAxis);

/// <summary>The collider geometry table of the physics layer, indexed by <see cref="ColliderShapeKind"/>. An undefined value is
/// refused.</summary>
internal static class ShapeGeometry
{
    private const string NoSurface = "A material surface must be finite.", NoSupport = "Support requires a finite collider.",
        NoUnion = "A rigid union requires finite collider surfaces.", NoPassage = "Passage participants require finite collider shapes.";

    private static readonly HollowProfile TubeProfile = new(false, (r, x, _) => new(r, r, x, x), _ => 4, (_, _) => false,
        HollowSolid.TubeSupport);
    private static readonly HollowProfile FrustumProfile = new(false, (r, x, z) => new(r, z, r - x, z - x), _ => 4, (_, _) => false,
        (in HollowSolid s, Vector3 d, Vector3 radial, Vector3 _) => HollowSolid.FrustumSupport(s, d, radial));
    private static readonly HollowProfile TorusProfile = new(true,
        (_, _, _) => throw new InvalidOperationException("An annular profile has no quadrilateral corners."),
        z => z == ColliderDeclaration.FullSweep ? 2 : 4, (face, x) => face == 1 && x == 0f,
        (in HollowSolid s, Vector3 d, Vector3 radial, Vector3 _) => HollowSolid.TorusSupport(s, d, radial));

    private static readonly ShapeGeometryRow[] Rows =
    [
        new(ColliderShapeKind.Sphere, null, _ => 1, (s, _) => MaterialSurface.SphereBounds(s),
            (s, _, u, v) => MaterialSurface.SpherePoint(s, u, v), MaterialSupport.Sphere,
            CylindricalContainmentQuery.Sphere, HollowContactQuery.SphereDistance, (r, _) => r, false),
        new(ColliderShapeKind.Box, null, _ => 6, MaterialSurface.BoxBounds, MaterialSurface.BoxPoint, MaterialSupport.Box,
            CylindricalContainmentQuery.Box, HollowContactQuery.BoxDistance, (_, h) => MathF.Sqrt(h.X * h.X + h.Y * h.Y + h.Z * h.Z), false),
        new(ColliderShapeKind.Plane, null, _ => Refuse<int>(NoSurface, "s"), (_, _) => Refuse<Vector2>(NoSurface, "s"),
            (_, _, _, _) => Refuse<Vector3>(NoSurface, "s"), (_, _) => Refuse<Vector3>(NoSupport, "shape"),
            (_, _, _) => Refuse<MaterialContainmentResult?>(NoSupport, "shape"), RefuseDistance,
            (_, _) => Refuse<float>(NoPassage, "scene"), false),
        new(ColliderShapeKind.Cylinder, null, _ => 3, MaterialSurface.CylinderBounds, MaterialSurface.CylinderPoint, MaterialSupport.Cylinder,
            (region, shape, limit) => CylindricalContainmentQuery.Coaxial(region, shape, limit, shape.Radius),
            HollowContactQuery.CylinderDistance, (r, h) => MathF.Sqrt(r * r + h.Y * h.Y), true),
        Hollow(ColliderShapeKind.Tube, TubeProfile, MaterialSurface.TubeBounds,
            (region, shape, limit) => CylindricalContainmentQuery.Coaxial(region, shape, limit, shape.Radius),
            (r, h) => MathF.Sqrt(r * r + h.Y * h.Y)),
        Hollow(ColliderShapeKind.Torus, TorusProfile, MaterialSurface.TorusBounds,
            (region, shape, limit) => shape.Hz == ColliderDeclaration.FullSweep
                ? CylindricalContainmentQuery.Coaxial(region, shape, limit, shape.Radius + shape.Hy) : null,
            (r, h) => r + h.Y),
        Hollow(ColliderShapeKind.Frustum, FrustumProfile, MaterialSurface.FrustumBounds,
            (region, shape, limit) => CylindricalContainmentQuery.Coaxial(region, shape, limit, MathF.Max(shape.Radius, shape.Hz)),
            (r, h) => MathF.Sqrt(MathF.Pow(MathF.Max(r, h.Z), 2) + h.Y * h.Y))
    ];

    /// <summary>The kind's geometry row; an undefined value is refused as an unsupported shape.</summary>
    public static ShapeGeometryRow Row(ColliderShapeKind kind) =>
        (uint)kind < (uint)Rows.Length ? Rows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The hollow kind's profile; a solid kind has none and is refused.</summary>
    public static HollowProfile Profile(ColliderShapeKind kind) =>
        Row(kind).Profile ?? throw new ArgumentException("A hollow solid requires a hollow collider kind.");

    /// <summary>The posed hollow solid of a hollow partner's lanes.</summary>
    public static HollowSolid Solid(HollowPartner p) => new(p.Shape, p.Position, p.U0, p.U1, p.U2, p.Radius, p.Hx, p.Hy, p.Hz);

    private static ShapeGeometryRow Hollow(ColliderShapeKind kind, HollowProfile profile, SurfaceBoundsRule bounds,
        ContainmentRule containment, Func<float, MetreVector, float> reach) =>
        new(kind, profile, s => profile.SurfaceCount(s.Hz), bounds, (s, face, u, v) => Solid(s).SurfacePoint(face, u, v),
            (s, d) => Solid(s).SupportNear(d, s.Position), containment, HollowDistance, reach, false);

    private static float HollowDistance(HollowPartner shape, Vector3 point, out Vector3 surface, out Vector3 outward) =>
        Solid(shape).Distance(point, out surface, out outward, out _);

    private static float RefuseDistance(HollowPartner shape, Vector3 point, out Vector3 surface, out Vector3 outward) =>
        throw new ArgumentException(NoUnion, nameof(shape));

    /// <summary>Refuses a kind the column does not serve, naming the parameter the column's public entry takes (s, shape or scene).</summary>
    private static T Refuse<T>(string message, string parameter) => throw new ArgumentException(message, parameter);
}
