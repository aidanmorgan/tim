using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Godot;
using ColliderDescriptor = CuriousContraptions.Abstractions.ColliderDescriptor;
using ColliderShapeKind = CuriousContraptions.Abstractions.ColliderShapeKind;

namespace CuriousContraptions;

/// <summary>Why a composed placement pose is refused, by placement path: the part at its grid pose would reach outside the bench
/// volume (<see cref="OutsideBench"/>); joined at a snap socket it would (<see cref="SnapOutsideBench"/>); rested on a top it would be
/// lifted outside it (<see cref="RestOutsideBench"/>), or into a Static part (<see cref="IntoPart"/>, for example a part lifted onto
/// a lower top into a higher box).</summary>
public enum PlacementRefusal : byte { None, OutsideBench, IntoPart, RestOutsideBench, SnapOutsideBench }

/// <summary>A composed placement: the pose, the snap-socket join that produced it (if any) and whether the pose is refused.</summary>
public readonly record struct ComposedPlacement(Vector3 Position, Quaternion Rotation, SnapJoin? Snap, PlacementRefusal Refusal);

/// <summary>The pose a new part takes at a bench point (F.6 F-1), one pure main-thread composition shared by the preview, the click
/// and the native tests: the 0.1 m grid, then a snap-socket join when one exists (D15), otherwise rest. Rest lifts a
/// Dynamic part that truly overlaps a Static part's collider whose top is flat and horizontal (a box face or an upright cylinder's
/// cap), lies within the part's vertical extent and lies under the part's x–z centre. The highest such top selects its owner; the
/// complete owner union supplies the vertical rest height. x, z and rotation are unchanged. A lifted pose is admitted only when it is clear of every Static part (beyond a 10⁻⁴ m
/// contact slop; coordinator decision B1, 23 Oct 2026). Every final pose (snap, grid or rest) is admitted only when the part's
/// world-space extent lies in the bench volume (x ∈ [−7, 7], y from the bench surface to 9, z ∈ [−4, 4] m; coordinator decisions on
/// 10.2a F3, 24 Oct 2026: the body, not its origin, on every placement path); otherwise it is refused. Geometry is the declared f32
/// colliders of the bundle (no part identity); it creates no command.</summary>
public sealed class PlacementPose(ICoreGeometry geometry, IBundleServices bundle)
{
    /// <summary>The placement grid (m).</summary>
    public const float Grid = .1f;
    /// <summary>A box's top is horizontal when one of its axes is vertical to within this cosine.</summary>
    public const float VerticalAxis = 1f - 1e-6f;
    /// <summary>A lifted part touching the top it rests on is not inside it: only a deeper overlap refuses the pose (m).</summary>
    public float ContactSlop => geometry.PlacementSlop;

    /// <summary>The volume a placement point must lie in: x ∈ [−7, 7], y ∈ [0, 9], z ∈ [−4, 4] m.</summary>
    public static bool Inside(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z) &&
        point.Z >= -4 && point.Z <= 4 && point.X >= -7 && point.X <= 7 && point.Y >= 0 && point.Y <= 9;

    private static readonly Vector3 BenchLow = new(-7f, WorkshopConstruction.WorkbenchSurface.Value, -4f);
    private static readonly Vector3 BenchHigh = new(7f, 9f, 4f);

    /// <summary>Whether the colliders' world-space extent lies in the bench volume: x ∈ [−7, 7], y from the bench surface to 9 and
    /// z ∈ [−4, 4] m, each less the contact slop a touching body may reach past it.</summary>
    private bool Within(Posed[] shapes)
    {
        var (min, max) = Extent(shapes);
        var (below, beyond) = (BenchLow - min, max - BenchHigh);
        return min.IsFinite() && max.IsFinite() && MathF.Max(MathF.Max(MathF.Max(below.X, below.Y), below.Z),
            MathF.Max(MathF.Max(beyond.X, beyond.Y), beyond.Z)) <= ContactSlop;
    }

    private static (Vector3 Min, Vector3 Max) Extent(Posed[] shapes)
    {
        var (min, max) = (Vector3.Inf, -Vector3.Inf);
        foreach (var shape in shapes)
        {
            min = min.Min(shape.Centre - new Vector3(shape.SupportDistance(Vector3.Left), shape.SupportDistance(Vector3.Down),
                shape.SupportDistance(Vector3.Forward)));
            max = max.Max(shape.Centre + new Vector3(shape.SupportDistance(Vector3.Right), shape.SupportDistance(Vector3.Up),
                shape.SupportDistance(Vector3.Back)));
        }
        return (min, max);
    }

    /// <summary>One placement shape's row (S6f, owner decision 24h): whether it is hollow (measured by its posed solid), round (a sphere,
    /// met at its exact closest point) or curved (a cylinder, whose separating axes include the closest-point direction); its reach,
    /// material partner and support distance; its flat-top axis and footprint; and its nearest point to an offset from its centre. A
    /// shape a column does not serve (no flat top, no closest-point rule) has a refusing function there. A posed collider carries its
    /// row itself, so no index can fall outside the table.</summary>
    private sealed record ShapeRow(bool Hollow, bool Round, bool Curved, Func<Posed, float> Reach,
        Func<Posed, HollowPartner> Partner, Func<Posed, Vector3, float> SupportDistance, Func<Posed, int?> Vertical,
        Func<Posed, int, Vector3, bool> Over, Func<Posed, Vector3, Vector3> Closest);

    private static readonly ShapeRow SphereRow = new(false, true, false, s => s.Radius,
        s => s.SolidPartner(ColliderShapeKind.Sphere, s.Radius), (s, _) => s.Radius, _ => null, (_, _, _) => NoFlatTop(),
        (_, _) => NoClosestRule());
    private static readonly ShapeRow BoxRow = new(false, false, false, s => s.HalfExtent.Length(),
        s => s.SolidPartner(ColliderShapeKind.Box, s.HalfExtent.X), BoxSupport, BoxVertical, BoxOver, ClosestOnBox);
    private static readonly ShapeRow CylinderRow = new(false, false, true, s => s.HalfExtent.Length(),
        s => s.SolidPartner(ColliderShapeKind.Cylinder, s.HalfExtent.X), CylinderSupport,
        s => MathF.Abs(s.Y.Y) >= VerticalAxis ? 1 : null, (s, _, point) => CylinderOver(s, point), ClosestOnCylinder);
    private static readonly ShapeRow HollowRow = new(true, false, false, s => s.Geometry.HollowReach(s.Solid),
        s => s.HollowSolidPartner, HollowSupport, _ => null, (_, _, _) => NoFlatTop(), (_, _) => NoClosestRule());

    /// <summary>The package collider kinds placement rests: each kind's placement row, or none for a kind placement has no rule for.
    /// Every kind the declaration's row marks hollow (<see cref="ColliderDescriptor.Hollow"/>) rests by its posed solid, so the hollow
    /// set has one source.</summary>
    private static readonly ShapeRow?[] Placements = PlacementShapes();

    private static ShapeRow?[] PlacementShapes()
    {
        var shapes = new ShapeRow?[(int)ColliderShapeKind.Frustum + 1];
        shapes[(int)ColliderShapeKind.Sphere] = SphereRow;
        shapes[(int)ColliderShapeKind.Box] = BoxRow;
        shapes[(int)ColliderShapeKind.Cylinder] = CylinderRow;
        for (var kind = 0; kind < shapes.Length; kind++)
            if (ColliderDescriptor.Hollow((ColliderShapeKind)kind)) shapes[kind] = HollowRow;
        return shapes;
    }

    private static ShapeRow Placement(ColliderShapeKind kind) =>
        (uint)kind < (uint)Placements.Length && Placements[(int)kind] is { } shape ? shape
            : throw new ArgumentException($"Placement rest has no rule for a {kind} collider.");

    private static bool NoFlatTop() => throw new InvalidOperationException("A shape without a flat top has no footprint.");

    private static Vector3 NoClosestRule() => throw new InvalidOperationException("Only a box or a cylinder has a closest-point rule here.");

    private static float BoxSupport(Posed s, Vector3 direction) =>
        MathF.Abs(s.X.Dot(direction)) * s.HalfExtent.X + MathF.Abs(s.Y.Dot(direction)) * s.HalfExtent.Y + MathF.Abs(s.Z.Dot(direction)) * s.HalfExtent.Z;

    private static float CylinderSupport(Posed s, Vector3 direction) =>
        MathF.Abs(s.Y.Dot(direction)) * s.HalfExtent.Y + s.HalfExtent.X * MathF.Sqrt(MathF.Max(0f, 1f - s.Y.Dot(direction) * s.Y.Dot(direction)));

    private static float HollowSupport(Posed s, Vector3 direction) => System.Numerics.Vector3.Dot(
        s.Geometry.HollowSupportNear(s.Solid, Numeric(direction), s.Solid.Position) - s.Solid.Position, Numeric(direction));

    /// <summary>One posed collider. A cylinder's axis is its local Y; its half-extents are (r, h, r). A hollow collider (Tube, Torus,
    /// Frustum) carries its posed solid, the narrowphase's own signed distance field.</summary>
    private readonly record struct Posed(ICoreGeometry Geometry, ShapeRow Row, Vector3 Centre, Vector3 X, Vector3 Y, Vector3 Z, Vector3 HalfExtent, float Radius,
        HollowSolidDeclaration Solid = default)
    {
        public Vector3 Axis(int i) => i switch { 0 => X, 1 => Y, _ => Z };
        public float HalfAlong(int i) => i switch { 0 => HalfExtent.X, 1 => HalfExtent.Y, _ => HalfExtent.Z };
        /// <summary>The shape's world vertical half-extent: its centre to its top.</summary>
        public float Height => SupportDistance(Vector3.Up);
        public float Reach => Row.Reach(this);
        public Posed Lift(float distance) => Moved(Vector3.Up * distance);
        public Posed Moved(Vector3 distance)
        {
            var centre = Centre + distance;
            return this with { Centre = centre, Solid = Row.Hollow
                ? new(Solid.Kind, Numeric(centre), Solid.X, Solid.Y, Solid.Z, Solid.Radius, Solid.LaneX, Solid.LaneY, Solid.LaneZ)
                : default };
        }
        public HollowPartner Partner => Row.Partner(this);
        public HollowPartner HollowSolidPartner =>
            new(Solid.Kind, Solid.Position, Solid.X, Solid.Y, Solid.Z, Solid.Radius, Solid.LaneX, Solid.LaneY, Solid.LaneZ);
        public HollowPartner SolidPartner(ColliderShapeKind kind, float radius) =>
            new(kind, Numeric(Centre), Numeric(X), Numeric(Y), Numeric(Z), radius, HalfExtent.X, HalfExtent.Y, HalfExtent.Z);
        /// <summary>The signed support distance from the collider origin along a unit direction: a box's projected half-extents, a cylinder's h·|a·n| + r·√(1 − (a·n)²).</summary>
        public float SupportDistance(Vector3 direction) => Row.SupportDistance(this, direction);
    }

    public ComposedPlacement Compose(IReadOnlyDictionary<PartId, PartDefinition> definitions,
        IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, Vector3 at, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var grid = at.Snapped(Vector3.One * Grid);
        if (SnapSockets.Find(definitions, placed, candidate, grid, rotation) is { } joined)
            return new(joined.Position, joined.Rotation, joined, Bounded(candidate.Part, joined.Position, joined.Rotation, PlacementRefusal.SnapOutsideBench));
        var (position, refusal) = Rest(placed, candidate, grid, rotation.Normalized());
        return new(position, rotation, null, refusal != PlacementRefusal.None ? refusal
            : Bounded(candidate.Part, position, rotation.Normalized(), PlacementRefusal.OutsideBench));
    }

    /// <summary>A pointer ray this near a collider meets it (m).</summary>
    private const float PointerReach = .001f;
    /// <summary>A part stands on a surface that leans up to 60 degrees; a steeper one is a side.</summary>
    private const float StandingLean = .5f;
    /// <summary>How far out from a side the way down to its foot is looked for (m).</summary>
    private const float SideClearance = .05f;
    /// <summary>How often the way down may meet another side before the last point met is taken.</summary>
    private const int SideSteps = 64;

    /// <summary>The point a part put down at the pointer stands on: the first point of the bench top's level, or of another part's
    /// collider, that the ray meets. Under a side, too steep to stand on, it is the first standing surface below. Null for a ray that
    /// does not look down.</summary>
    public Vector3? Under(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, Vector3 origin, Vector3 direction)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var ray = direction.Normalized();
        if (!(ray.Y < 0f)) return null;
        return Standing(Geometry(placed, candidate, everyPart: true), origin, ray);
    }

    private Vector3 Standing(List<(GpuBodyId Owner, Posed Shape)> shapes, Vector3 origin, Vector3 ray)
    {
        var (point, outward) = Met(shapes, origin, ray);
        for (var step = 0; step < SideSteps && outward.Y < StandingLean; step++)
            (point, outward) = Met(shapes, point + outward * SideClearance, Vector3.Down);
        return point;
    }

    /// <summary>The first surface point a downward ray meets, and that surface's outward normal. Each step along the ray is the
    /// collider's own distance, so it never passes a surface.</summary>
    private (Vector3 Point, Vector3 Outward) Met(List<(GpuBodyId Owner, Posed Shape)> shapes, Vector3 origin, Vector3 ray)
    {
        var reach = (BenchLow.Y - origin.Y) / ray.Y;
        var (point, outward) = ((origin + ray * reach) with { Y = BenchLow.Y }, Vector3.Up);
        foreach (var (_, shape) in shapes)
        {
            var middle = (shape.Centre - origin).Dot(ray);
            if ((origin + ray * middle).DistanceTo(shape.Centre) > shape.Reach + PointerReach) continue;
            var end = MathF.Min(reach, middle + shape.Reach);
            for (var at = MathF.Max(0f, middle - shape.Reach - PointerReach); at < end;)
            {
                var distance = geometry.SurfaceDistance(shape.Partner, Numeric(origin + ray * at), out var surface, out var normal);
                if (distance <= PointerReach)
                {
                    (reach, point, outward) = (at, ToGodot(surface), ToGodot(normal));
                    break;
                }
                at += distance;
            }
        }
        return (point, outward);
    }

    /// <summary>The pose of a part put down on the point under the pointer: x and z on the grid, moved inside the bench where the part
    /// is too wide for its edge, standing at the point's height. Where that place is taken it stands beside the part in its way, still
    /// over the pointer and on the same level, or at the nearest free height above, whichever is nearer. <paramref name="raised"/>
    /// lifts it from there to a grid height. A snap socket in reach joins it, as on every placement path.</summary>
    public ComposedPlacement PutDown(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        SnapMover candidate, Vector3 onto, float raised, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        rotation = rotation.Normalized();
        if (Stander(placed, candidate, onto, rotation) is not { } part)
            return new(new(Mathf.Snapped(onto.X, Grid), onto.Y + raised, Mathf.Snapped(onto.Z, Grid)), rotation, null, PlacementRefusal.None);
        ComposedPlacement? Joined(Vector3 at) => SnapSockets.Find(definitions, placed, candidate, at, rotation) is { } joined
            ? new(joined.Position, joined.Rotation, joined, Within(Pose(Colliders(candidate), joined.Position, joined.Rotation))
                ? PlacementRefusal.None : PlacementRefusal.SnapOutsideBench)
            : null;
        if (Joined(Raise(part.At, raised)) is { } beside) return beside;
        var stand = Clear(part, part.At, held: false);
        if (raised > 0f) stand = Clear(part, Raise(stand, raised), held: true);
        return Joined(stand) ?? new(stand, rotation, null,
            Within(Array.ConvertAll(part.Shapes, shape => shape.Moved(stand - part.Onto))) ? PlacementRefusal.None : PlacementRefusal.OutsideBench);
    }

    /// <summary>The surface point below a placed part, and how far above its standing place there it is held (m): zero for one that
    /// stands. <see cref="PutDown"/> at that point, raised as far, gives the part its place back.</summary>
    public (Vector3 Onto, float Raised) Held(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, Vector3 position, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var foot = position with { Y = position.Y - Footing(candidate, rotation) + BenchLow.Y };
        var onto = Standing(Geometry(placed, candidate.Body, everyPart: true), foot, Vector3.Down);
        if (Stander(placed, candidate, onto, rotation.Normalized()) is not { } part) return (onto, 0f);
        var raised = position.Y - Clear(part, part.At, held: false).Y;
        return (onto, raised > Grid * .5f ? raised : 0f);
    }

    /// <summary>The height of a part's origin when it stands on the bench top (m).</summary>
    public float Footing(SnapMover candidate, Quaternion rotation) =>
        DeclaredPhysics.Contains(candidate.Part) && Pose(Colliders(candidate), Vector3.Zero, rotation.Normalized()) is { Length: > 0 } shapes
            ? BenchLow.Y - Extent(shapes).Min.Y : BenchLow.Y;

    /// <summary>A height within this part of a grid step above a grid height is that grid height.</summary>
    private const float GridRounding = .01f;

    private static Vector3 Raise(Vector3 at, float raised) =>
        raised > 0f ? at with { Y = MathF.Ceiling((at.Y + raised) / Grid - GridRounding) * Grid } : at;

    private IReadOnlyList<ColliderDescriptor> Colliders(SnapMover candidate) =>
        bundle.Colliders(DeclaredPhysics.Of(candidate.Part), candidate.Parameters?.ToBundleValues());

    /// <summary>A part being put down: its colliders with its origin on the pointer's point, the origin at which it stands there, the
    /// first and last grid places at which its width stays on the bench, half its width and depth, and the other parts' colliders.</summary>
    private readonly record struct Standee(Posed[] Shapes, Vector3 Onto, Vector3 At, Vector3 Low, Vector3 High, Vector3 Half,
        List<(GpuBodyId Owner, Posed Shape)> Others);

    private Standee? Stander(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, Vector3 onto, Quaternion rotation)
    {
        // An undeclared part, or one without a collider, has no geometry to stand; capturing it is the placement's own typed refusal.
        if (!DeclaredPhysics.Contains(candidate.Part) || Pose(Colliders(candidate), onto, rotation) is not { Length: > 0 } shapes) return null;
        var (min, max) = Extent(shapes);
        var low = ((BenchLow - (min - onto)) / Grid - Vector3.One * GridRounding).Ceil() * Grid;
        var high = ((BenchHigh - (max - onto)) / Grid + Vector3.One * GridRounding).Floor() * Grid;
        static float Inside(float at, float least, float most) => MathF.Max(least, MathF.Min(most, Mathf.Snapped(at, Grid)));
        var at = new Vector3(Inside(onto.X, low.X, high.X), onto.Y + onto.Y - min.Y, Inside(onto.Z, low.Z, high.Z));
        return new(shapes, onto, at, low, high, (max - min) * .5f, Geometry(placed, candidate.Body, everyPart: true));
    }

    /// <summary>How far apart the heights tried above a taken place are (m): a free gap lower than this may be passed over.</summary>
    private const float ClearanceStep = .05f;

    /// <summary>The place nearest <paramref name="at"/> where the part overlaps no other: there, beside what is in the way, or above
    /// it. Unless the part is <paramref name="held"/> in the air, a place beside has the pointer's surface under the part's centre.</summary>
    private Vector3 Clear(Standee part, Vector3 at, bool held)
    {
        bool Taken(Vector3 place)
        {
            foreach (var shape in part.Shapes)
            {
                var moved = shape.Moved(place - part.Onto);
                foreach (var (_, other) in part.Others)
                    if (moved.Centre.DistanceTo(other.Centre) < moved.Reach + other.Reach && Overlaps(moved, other, 0f)) return true;
            }
            return false;
        }
        bool Level(Vector3 place) =>
            MathF.Abs(Met(part.Others, new(place.X, part.Onto.Y + PointerReach * 2f, place.Z), Vector3.Down).Point.Y - part.Onto.Y) <= PointerReach;
        if (!Taken(at)) return at;
        var (taken, free) = (at.Y, at.Y + ClearanceStep);
        while (Taken(at with { Y = free })) (taken, free) = (free, free + ClearanceStep);
        while (free - taken > ContactSlop * .5f)
        {
            var middle = taken + (free - taken) * .5f;
            if (Taken(at with { Y = middle })) taken = middle; else free = middle;
        }
        var above = at with { Y = free };
        if (free - at.Y <= Grid) return above;
        var beside = new List<Vector3>();
        for (var x = -MathF.Floor(part.Half.X / Grid); x <= part.Half.X / Grid; x++)
            for (var z = -MathF.Floor(part.Half.Z / Grid); z <= part.Half.Z / Grid; z++)
            {
                var place = at + new Vector3(x * Grid, 0f, z * Grid);
                if (at.DistanceTo(place) < free - at.Y && place.X >= part.Low.X - PointerReach && place.X <= part.High.X + PointerReach &&
                    place.Z >= part.Low.Z - PointerReach && place.Z <= part.High.Z + PointerReach) beside.Add(place);
            }
        foreach (var place in beside.OrderBy(place => at.DistanceSquaredTo(place)))
            if (!Taken(place) && (held || Level(place))) return place;
        return above;
    }

    /// <summary>The one bench-volume rule of every placement path (snap, grid and rest): the part's declared colliders at its default
    /// parameters, posed at the final pose, must lie in the bench volume (<see cref="Within"/>), or the pose is refused with the path's
    /// <paramref name="outside"/> reason. An undeclared part, or one that declares no collider, has no geometry to bound; capturing an
    /// undeclared part is the placement's own typed refusal.</summary>
    private PlacementRefusal Bounded(PartId part, Vector3 position, Quaternion rotation, PlacementRefusal outside) =>
        !DeclaredPhysics.Contains(part) || DeclaredPhysics.Of(part).Colliders.Count == 0 ||
        Within(Pose(bundle.Colliders(DeclaredPhysics.Of(part)), position, rotation))
            ? PlacementRefusal.None : outside;

    private (Vector3 Position, PlacementRefusal Refusal) Rest(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate,
        Vector3 at, Quaternion rotation)
    {
        // An undeclared part has no geometry to rest; capturing it is the placement's own typed refusal.
        if (!DeclaredPhysics.Contains(candidate.Part)) return (at, PlacementRefusal.None);
        var entry = DeclaredPhysics.Of(candidate.Part);
        if (entry.Mechanical?.KinematicMode != KinematicMode.Dynamic) return (at, PlacementRefusal.None);
        var shapes = Pose(bundle.Colliders(entry), at, rotation);
        float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
        foreach (var shape in shapes)
        {
            bottom = MathF.Min(bottom, shape.Centre.Y - shape.SupportDistance(Vector3.Down));
            top = MathF.Max(top, shape.Centre.Y + shape.Height);
        }
        var statics = Geometry(placed, candidate.Body, everyPart: false);
        float? rest = null;
        var owner = default(GpuBodyId);
        foreach (var item in statics)
        {
            var support = item.Shape;
            if (Vertical(support) is not { } up) continue;
            var surface = support.Centre.Y + support.Height;
            if (surface < bottom || surface > top || !Over(support, up, at) || !Array.Exists(shapes, shape => Overlaps(shape, support, 0f))) continue;
            if (rest is not { } highest || surface > highest || surface == highest && item.Owner.Value < owner.Value)
                (rest, owner) = (surface, item.Owner);
        }
        // A grid pose that rests on nothing is returned unrefused; Construct judges an overlap through the one admission rule.
        if (rest is not { } y) return (at, PlacementRefusal.None);
        // The lifted pose must stay in the bench volume and clear every Static solid (B1). A hollow static's wall is judged at Construct
        // by the one admission rule, so it is skipped here.
        var lift = y - bottom;
        var intervals = new Stack<(float Low, float High)>(32);
        foreach (var item in statics)
            if (item.Owner == owner)
                foreach (var shape in shapes)
                    lift = RestAbove(shape, item.Shape, lift, intervals);
        var lifted = at with { Y = at.Y + lift };
        var raised = Pose(bundle.Colliders(entry), lifted, rotation);
        if (!Within(raised)) return (lifted, PlacementRefusal.RestOutsideBench);
        foreach (var other in statics)
            if (!other.Shape.Row.Hollow && Array.Exists(raised, shape => Overlaps(shape, other.Shape, ContactSlop)))
                return (lifted, PlacementRefusal.IntoPart);
        return (lifted, PlacementRefusal.None);
    }

    /// <summary>The posed colliders of the placed parts other than the candidate: of every part, or of the Static ones only.</summary>
    private List<(GpuBodyId Owner, Posed Shape)> Geometry(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, bool everyPart)
    {
        var found = new List<(GpuBodyId Owner, Posed Shape)>(32);
        foreach (var instance in placed)
        {
            if (instance.Id == candidate) continue;
            var other = DeclaredPhysics.Of(instance.PartId);
            if (!everyPart && (other.Mechanical?.KinematicMode ?? KinematicMode.Static) != KinematicMode.Static) continue;
            var (position, turn) = SnapSockets.Pose(instance);
            foreach (var shape in Pose(bundle.Colliders(other, DeclaredPhysics.Parameters(instance)), position, turn))
                found.Add((instance.Id, shape));
        }
        return found;
    }

    private Posed[] Pose(IReadOnlyList<ColliderDescriptor> colliders, Vector3 position, Quaternion turn)
    {
        var result = new Posed[colliders.Count];
        for (var i = 0; i < colliders.Count; i++)
        {
            var c = colliders[i];
            var row = Placement(c.ShapeKind);
            var local = (turn * new Quaternion(c.Rotation.X, c.Rotation.Y, c.Rotation.Z, c.Rotation.W)).Normalized();
            var centre = position + turn * new Vector3(c.Offset.X, c.Offset.Y, c.Offset.Z);
            var (x, y, z) = (local * Vector3.Right, local * Vector3.Up, local * Vector3.Back);
            result[i] = new(geometry, row, centre, x, y, z, new(c.HalfExtents.X, c.HalfExtents.Y, c.HalfExtents.Z), row.Round ? c.HalfExtents.X : 0f,
                row.Hollow ? new HollowSolidDeclaration(ExtractedCollider.Admit(c).ShapeKind, Numeric(centre), Numeric(x), Numeric(y), Numeric(z),
                    c.Radius, c.HalfExtents.X, c.HalfExtents.Y, c.HalfExtents.Z) : default);
        }
        return result;
    }

    /// <summary>The point of the box nearest a point, both relative to the box's centre.</summary>
    private static Vector3 ClosestOnBox(Posed box, Vector3 offset)
    {
        var closest = Vector3.Zero;
        for (var i = 0; i < 3; i++)
            closest += box.Axis(i) * Math.Clamp(offset.Dot(box.Axis(i)), -box.HalfAlong(i), box.HalfAlong(i));
        return closest;
    }

    /// <summary>The point of the solid cylinder (axis its local Y, half-height h, radius r) nearest a point, both relative to its centre:
    /// the axial coordinate clamped to [−h, h] and the radial part clamped to r.</summary>
    private static Vector3 ClosestOnCylinder(Posed cylinder, Vector3 offset)
    {
        var along = offset.Dot(cylinder.Y);
        var radial = offset - cylinder.Y * along;
        var distance = radial.Length();
        if (distance > cylinder.HalfExtent.X) radial *= cylinder.HalfExtent.X / distance;
        return cylinder.Y * Math.Clamp(along, -cylinder.HalfExtent.Y, cylinder.HalfExtent.Y) + radial;
    }

    /// <summary>The vertical axis of a shape whose top is flat and horizontal: any vertical axis of a box, or an upright cylinder's own
    /// axis (its cap). A sphere, and a cylinder on its side, have no flat top.</summary>
    private static int? Vertical(Posed shape) => shape.Row.Vertical(shape);

    private static int? BoxVertical(Posed shape)
    {
        for (var i = 0; i < 3; i++) if (MathF.Abs(shape.Axis(i).Y) >= VerticalAxis) return i;
        return null;
    }

    /// <summary>Whether the x–z point lies over the top's footprint, edges included: a box's two horizontal axes, or an upright
    /// cylinder's cap disc.</summary>
    private static bool Over(Posed shape, int up, Vector3 point) => shape.Row.Over(shape, up, point);

    private static bool CylinderOver(Posed shape, Vector3 point)
    {
        var offset = point - shape.Centre;
        return offset.X * offset.X + offset.Z * offset.Z <= shape.HalfExtent.X * shape.HalfExtent.X;
    }

    private static bool BoxOver(Posed shape, int up, Vector3 point)
    {
        var offset = point - shape.Centre;
        for (var i = 0; i < 3; i++)
            if (i != up && MathF.Abs(offset.Dot(shape.Axis(i))) > shape.HalfAlong(i)) return false;
        return true;
    }

    /// <summary>A true overlap: the shapes interpenetrate by more than <paramref name="slop"/>; touching is not overlapping. A sphere
    /// meets a box or a cylinder at its exact closest point. Other pairs are tested on separating axes with each shape's exact
    /// projection: both frames' axes and their cross products and, when a cylinder takes part, the direction between the two
    /// shapes' closest points, so a part diagonally beside a cylinder (inside its bounding square, outside its round side) is not
    /// overlapping.</summary>
    private bool Overlaps(Posed shape, Posed box, float slop)
    {
        if (box.Row.Hollow) return OverlapsHollow(shape, box.Solid, slop);
        if (shape.Row.Hollow) return OverlapsHollow(box, shape.Solid, slop);
        if (box.Row.Round)
        {
            if (!shape.Row.Round) return Overlaps(box, shape, slop);
            var reach = shape.Radius + box.Radius - slop;
            return (shape.Centre - box.Centre).LengthSquared() < reach * reach;
        }
        var offset = shape.Centre - box.Centre;
        if (shape.Row.Round)
        {
            var closest = box.Row.Closest(box, offset);
            var radius = shape.Radius - slop;
            return (offset - closest).LengthSquared() < radius * radius;
        }
        // Separating axes: the 3 + 3 face normals, the 9 edge cross products and, with a cylinder, the closest-point direction; a gap
        // or contact on any one separates them.
        Span<Vector3> axes = stackalloc Vector3[16];
        var count = 0;
        for (var i = 0; i < 3; i++) { axes[count++] = shape.Axis(i); axes[count++] = box.Axis(i); }
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                var cross = shape.Axis(i).Cross(box.Axis(j));
                if (cross.LengthSquared() > 1e-12f) axes[count++] = cross.Normalized();
            }
        if (shape.Row.Curved || box.Row.Curved) Closest(shape, box, axes, ref count);
        for (var k = 0; k < count; k++)
        {
            var axis = axes[k];
            if (MathF.Abs(offset.Dot(axis)) >= shape.SupportDistance(axis) + box.SupportDistance(axis) - slop) return false;
        }
        return true;
    }

    /// <summary>Alternating projection between two convex shapes: from the second's centre, project onto the first, then back onto
    /// the second, a fixed <see cref="ProjectionSteps"/> times. For disjoint shapes this converges to their closest points, whose
    /// difference is a separating direction; overlapping shapes meet at a common point and add no axis.</summary>
    private static void Closest(Posed a, Posed b, Span<Vector3> axes, ref int count)
    {
        var q = b.Centre;
        var p = q;
        for (var step = 0; step < ProjectionSteps; step++)
        {
            p = Nearest(a, q);
            q = Nearest(b, p);
        }
        var direction = p - q;
        if (direction.LengthSquared() > 1e-12f) axes[count++] = direction.Normalized();
    }

    private const int ProjectionSteps = 64;

    private static System.Numerics.Vector3 Numeric(Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Uses the production hollow contact measurements for placement admission.</summary>
    private bool OverlapsHollow(Posed shape, HollowSolidDeclaration hollow, float slop)
    {
        return geometry.HollowOverlaps(shape.Partner, hollow, slop);
    }

    /// <summary>Highest occupied vertical interval for one pair, without assuming a hollow union is monotone.
    /// Analytic enclosing-volume rejection only; sampled contact minima are never clearance bounds.</summary>
    private float RestAbove(Posed moving, Posed support, float minimum, Stack<(float Low, float High)> intervals)
    {
        var low = MathF.Max(minimum, support.Centre.Y - support.SupportDistance(Vector3.Down) - moving.Centre.Y - moving.Height);
        var high = support.Centre.Y + support.Height - moving.Centre.Y + moving.SupportDistance(Vector3.Down);
        if (!(high > low)) return minimum;
        intervals.Clear();
        intervals.Push((low, high));
        while (intervals.TryPop(out var interval))
        {
            var middle = interval.Low + (interval.High - interval.Low) * .5f;
            var half = (interval.High - interval.Low) * .5f;
            var posed = moving.Lift(middle);
            if (ClearInterval(posed, support, half)) continue;
            if (interval.High - interval.Low <= ContactSlop || middle == interval.Low || middle == interval.High)
            {
                if (Overlaps(moving.Lift(interval.High), support, 0f)) return interval.High;
                var occupied = Overlaps(posed, support, 0f) ? middle : interval.Low;
                if (!Overlaps(moving.Lift(occupied), support, 0f)) continue;
                var clear = interval.High;
                // Refine the discovered surface boundary, keeping the clear side. The same36-step
                // budget as the hollow query ends early when f32 has no interior parameter.
                for (var step = 0; step < 36; step++)
                {
                    var probe = occupied + (clear - occupied) * .5f;
                    if (probe == occupied || probe == clear) break;
                    if (Overlaps(moving.Lift(probe), support, 0f)) occupied = probe;
                    else clear = probe;
                }
                return clear;
            }
            // LIFO: visit upper intervals first, retaining disconnected lower intervals until they are ruled out.
            intervals.Push((interval.Low, middle));
            intervals.Push((middle, interval.High));
        }
        return minimum;
    }

    private bool ClearInterval(Posed moving, Posed support, float halfTranslation)
    {
        for (var index = 0; index < 3; index++)
        {
            var axis = index switch { 0 => Vector3.Right, 1 => Vector3.Up, _ => Vector3.Back };
            var travel = MathF.Abs(axis.Y) * halfTranslation;
            var delta = (moving.Centre - support.Centre).Dot(axis);
            if (delta > support.SupportDistance(axis) + moving.SupportDistance(-axis) + travel + ContactSlop ||
                -delta > moving.SupportDistance(axis) + support.SupportDistance(-axis) + travel + ContactSlop) return true;
        }
        var distance = geometry.SurfaceDistance(support.Partner, Numeric(moving.Centre), out _, out _);
        if (distance > moving.Reach + halfTranslation + ContactSlop) return true;
        distance = geometry.SurfaceDistance(moving.Partner, Numeric(support.Centre), out _, out _);
        return distance > support.Reach + halfTranslation + ContactSlop;
    }

    /// <summary>The point of a box or cylinder nearest a world point.</summary>
    private static Vector3 Nearest(Posed shape, Vector3 point) => shape.Centre + shape.Row.Closest(shape, point - shape.Centre);
}
