using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Which surface of a hollow solid a closest point lies on: the end rim at −h (a torus's end face at a = 0), the outer wall,
/// the end rim at +h (a torus's end face at a = θ) or the bore.</summary>
public enum HollowSurface : byte { Start = 0, Outer = 1, End = 2, Bore = 3 }

/// <summary>A posed finite or plane partner for the shared hollow contact query.</summary>
public readonly record struct HollowPartner(ColliderShapeKind Shape, Vector3 Position, Vector3 U0, Vector3 U1, Vector3 U2,
    float Radius, float Hx, float Hy, float Hz);
public enum MaterialQueryResult : byte { Clear, Intersecting, Unresolved }

/// <summary>How a hollow contact candidate was found. <see cref="Material"/> and <see cref="Axis"/> are supporting pairs (the normal
/// lies in both surfaces' normal cones; <see cref="Axis"/> on a cylinder's curved side rolls on its axis). <see cref="Witness"/> is a
/// hollow pair's surface witness: the deepest point of one surface in the other solid, its normal the direction in that solid's
/// incident cone best aligned with the first surface's reversed cone. A candidate is a contact at every depth; a witness whose surfaces
/// are co-oriented has no such direction and is not a candidate, though its depth still counts for admission (Hollow SDF Geometry §3).</summary>
public enum HollowContactSupport : byte { Material, Axis, Witness }
public readonly record struct HollowContact(Vector3 Normal, Vector3 Point, float Gap, int Feature, HollowContactSupport Support);

/// <summary>A wheel that a rope runs over: its centre in the world and the radius at which the rope lies.</summary>
public readonly record struct RouteGuide(Vector3 Centre, float Radius);

/// <summary>Which ends of a rope are loads that will hang from it as the machine starts: none, both, only the first or only the last.</summary>
public enum RopeLoads : uint { Held = 1, Hang = 2, FirstHangs = 3, LastHangs = 4 }

/// <summary>What makes an end of a rope a load. The start of a Run and the length of a rope on the bench share it.</summary>
public static class RopeLoad
{
    /// <summary>Whether a free body falls, from its upward accelerations by gravity and by the air.</summary>
    public static bool Falls(float gravity, float lift) => gravity + lift < 0f;

    public static RopeLoads Of(bool firstFalls, bool lastFalls) => (firstFalls, lastFalls) switch
    {
        (true, true) => RopeLoads.Hang,
        (true, false) => RopeLoads.FirstHangs,
        (false, true) => RopeLoads.LastHangs,
        (false, false) => RopeLoads.Held
    };
}

/// <summary>The rope on one wheel: it turns by <see cref="Sweep"/> about <see cref="Normal"/> from the entry to the exit. A wheel that the
/// rope has left has no sweep, and its entry and exit are one point of the straight piece that passes it.</summary>
public readonly record struct RouteGuideArc(
    Vector3 Entry,
    Vector3 Exit,
    Vector3 Normal,
    float Sweep,
    float Length);

/// <summary>The path of a tight rope. A pull is the direction and the size, for a tension of one, of the force on an end or on a wheel: how
/// much shorter the path becomes for each metre that the point moves along it. The legs are the straight pieces between the ends and the
/// wheels, one more than the wheels; legs and arcs together are the total length.</summary>
public readonly record struct EvaluatedRopeRoute(
    Vector3 PullA,
    Vector3 PullB,
    ReadOnlyMemory<Vector3> GuidePulls,
    ReadOnlyMemory<RouteGuideArc> Arcs,
    ReadOnlyMemory<float> Legs,
    float TotalLength);

public readonly record struct HollowSolidDeclaration(ColliderShapeKind Kind, Vector3 Position, Vector3 X, Vector3 Y, Vector3 Z,
    float Radius, float LaneX, float LaneY, float LaneZ);

public interface ICoreGeometry
{
    float PlacementSlop { get; }
    float HollowReach(HollowSolidDeclaration declaration);
    Vector3 HollowSupportNear(HollowSolidDeclaration declaration, Vector3 direction, Vector3 near);
    bool HollowOverlaps(HollowPartner partner, HollowSolidDeclaration declaration, float slop);
    float SurfaceDistance(HollowPartner partner, Vector3 point, out Vector3 surface, out Vector3 outward);
    /// <summary>The points through which a span is drawn: its piece, straight or hanging, and the arc on the wheel after it.</summary>
    Vector3[] DrawRope(RopeSpanRead span);
    /// <summary>The path of a tight rope over its guides, in their order, as it is laid when the machine starts: on the side of each guide
    /// where its mark lies, or, where both ends are loads, on the side from which they will hang. Beside a single load it is straight where
    /// it passes the guide on the side of the mark without touching it. A mark is a direction from the guide's centre.</summary>
    EvaluatedRopeRoute EvaluateRopeRoute(Vector3 from, Vector3 destination, ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<Vector3> marks,
        RopeLoads loads);
}
