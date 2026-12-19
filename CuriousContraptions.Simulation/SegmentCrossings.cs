using System;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>A segment's crossings of one collider's material (ENGINE-SPATIAL-QUERIES D9): each maximal open interval of the segment
/// inside the material, clipped to [0, 1]. Sphere, box (slab), cylinder and plane are closed form; tube, frustum and torus march their
/// signed distance (unit Lipschitz) with step max(|φ|, <see cref="Resolution"/>), refine each sign change by bisection to
/// <see cref="Resolution"/> and stop after <see cref="Budget"/> evaluations, the unmarched remainder then being one
/// <see cref="CrossingKind.Unresolved"/> crossing. Hollow bores are not material, so a segment along a bore crosses nothing. A segment
/// that only touches a surface does not enter it. A chord shorter than <see cref="Resolution"/> through a hollow wall can be missed,
/// which is the cast's resolution.</summary>
internal static class SegmentCrossings
{
    /// <summary>The marched kinds' length resolution, 10 µm.</summary>
    public const float Resolution = 1e-5f;
    /// <summary>The marched kinds' evaluation budget per collider. A segment grazing a wall of curvature radius R at a gap g under the
    /// resolution needs about 2√(2R/Resolution) evaluations to approach and leave it plus 2√(2R·Resolution)/Resolution to pass it at the
    /// floor step: about 1,300 for R = 0.5 m and 2,200 for R = 1.5 m, so 4,096 resolves every graze at Workshop scales; an ordinary
    /// segment takes tens.</summary>
    public const int Budget = 4096;

    /// <summary>Adds the crossings of <paramref name="from"/>→<paramref name="to"/> with <paramref name="collider"/>'s material to the
    /// current input of <paramref name="results"/>. A zero-length segment crosses a material it lies strictly inside, as [0, 0].</summary>
    public static void Cast(SimCollider collider, Vector3 from, Vector3 to, QueryResults<SegmentCrossing> results)
    {
        var d = to - from;
        if (d == Vector3.Zero)
        {
            if (SignedDistance(collider, from) < 0f) results.Add(new(collider.Index, CrossingKind.Material, 0, 0f, 0f, Vector3.Zero, true));
            return;
        }
        switch (collider.Shape)
        {
            case ShapeKind.Sphere: Sphere(collider, from, d, results); return;
            case ShapeKind.Box: Box(collider, from, d, results); return;
            case ShapeKind.Cylinder: Cylinder(collider, from, d, results); return;
            case ShapeKind.Plane: Plane(collider, from, d, results); return;
            case ShapeKind.Tube or ShapeKind.Torus or ShapeKind.Frustum: March(collider, from, d, results); return;
            default: throw new ArgumentException("A segment cast requires an admitted collider shape.", nameof(collider));
        }
    }

    /// <summary>The signed distance from <paramref name="point"/> to the collider's material surface (negative inside); a plane's is its
    /// height above the plane along its normal.</summary>
    public static float SignedDistance(SimCollider collider, Vector3 point) => collider.Shape == ShapeKind.Plane
        ? Vector3.Dot(point - collider.Position, collider.U1)
        : HollowContactQuery.SurfaceDistance(WorkshopCollisionKernels.Partner(collider), point, out _, out _);

    private static void Sphere(SimCollider c, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results)
    {
        var f = from - c.Position;
        var a = Vector3.Dot(d, d);
        var b = Vector3.Dot(f, d);
        var discriminant = b * b - a * (Vector3.Dot(f, f) - c.Radius * c.Radius);
        if (!(discriminant > 0f)) return;
        var root = MathF.Sqrt(discriminant);
        var (near, far) = ((-b - root) / a, (-b + root) / a);
        Emit(c, results, near, far, 0, near < 0f ? Vector3.Zero : Vector3.Normalize(f + near * d));
    }

    private static void Box(SimCollider c, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results)
    {
        var o = from - c.Position;
        Span<Vector3> axes = [c.U0, c.U1, c.U2];
        Span<float> half = [c.Hx, c.Hy, c.Hz];
        var (near, far) = (float.NegativeInfinity, float.PositiveInfinity);
        var feature = 0;
        var normal = Vector3.Zero;
        for (var k = 0; k < 3; k++)
        {
            var position = Vector3.Dot(o, axes[k]);
            var direction = Vector3.Dot(d, axes[k]);
            if (!Slab(position, direction, half[k], ref near, ref far, out var entered, out var sign)) return;
            if (!entered) continue;
            feature = 2 * k + (sign > 0f ? 0 : 1);
            normal = sign * axes[k];
        }
        Emit(c, results, near, far, feature, normal);
    }

    private static void Cylinder(SimCollider c, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results)
    {
        var o = from - c.Position;
        var radial = new Vector2(Vector3.Dot(o, c.U0), Vector3.Dot(o, c.U2));
        var radialDirection = new Vector2(Vector3.Dot(d, c.U0), Vector3.Dot(d, c.U2));
        var (near, far) = (float.NegativeInfinity, float.PositiveInfinity);
        var a = Vector2.Dot(radialDirection, radialDirection);
        var cc = Vector2.Dot(radial, radial) - c.Radius * c.Radius;
        if (a == 0f)
        {
            if (!(cc < 0f)) return;
        }
        else
        {
            var b = Vector2.Dot(radial, radialDirection);
            var discriminant = b * b - a * cc;
            if (!(discriminant > 0f)) return;
            var root = MathF.Sqrt(discriminant);
            (near, far) = ((-b - root) / a, (-b + root) / a);
        }
        var side = near;
        if (!Slab(Vector3.Dot(o, c.U1), Vector3.Dot(d, c.U1), c.Hy, ref near, ref far, out var cap, out var sign)) return;
        if (cap) { Emit(c, results, near, far, sign > 0f ? 1 : 2, sign * c.U1); return; }
        var at = radial + side * radialDirection;
        Emit(c, results, near, far, 0, near < 0f ? Vector3.Zero : Vector3.Normalize(at.X * c.U0 + at.Y * c.U2));
    }

    private static void Plane(SimCollider c, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results)
    {
        var height = Vector3.Dot(from - c.Position, c.U1);
        var rate = Vector3.Dot(d, c.U1);
        if (rate == 0f)
        {
            if (height < 0f) Emit(c, results, float.NegativeInfinity, float.PositiveInfinity, 0, Vector3.Zero);
            return;
        }
        var cross = -height / rate;
        if (rate > 0f) Emit(c, results, float.NegativeInfinity, cross, 0, Vector3.Zero);
        else Emit(c, results, cross, float.PositiveInfinity, 0, c.U1);
    }

    /// <summary>Narrows (near, far) by the open slab |position + t·direction| &lt; half; false when the interval is empty. Entered is
    /// true when this slab's entry became the interval's entry, with the sign of the face entered.</summary>
    private static bool Slab(float position, float direction, float half, ref float near, ref float far, out bool entered, out float sign)
    {
        entered = false;
        sign = 0f;
        if (direction == 0f) return MathF.Abs(position) < half && near < far;
        var low = (-half - position) / direction;
        var high = (half - position) / direction;
        var faceSign = -1f;
        if (low > high) { (low, high) = (high, low); faceSign = 1f; }
        if (low > near) { near = low; entered = true; sign = faceSign; }
        far = MathF.Min(far, high);
        return near < far;
    }

    /// <summary>Adds the material crossing (near, far) clipped to [0, 1] when it is non-empty; a crossing starting before 0 starts inside,
    /// with feature 0 and a zero normal.</summary>
    private static void Emit(SimCollider c, QueryResults<SegmentCrossing> results, float near, float far, int feature, Vector3 normal)
    {
        var entry = MathF.Max(near, 0f);
        var exit = MathF.Min(far, 1f);
        if (!(entry < exit)) return;
        var inside = near < 0f;
        results.Add(new(c.Index, CrossingKind.Material, inside ? 0 : feature, entry, exit, inside ? Vector3.Zero : normal, inside));
    }

    private static void March(SimCollider c, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results)
    {
        var solid = WorkshopCollisionKernels.Hollow(c);
        var length = d.Length();
        var evaluations = 1;
        var t = 0f;
        var phi = solid.Distance(from);
        var inside = phi < 0f;
        var (open, entry, startsInside, normal) = (inside, 0f, inside, Vector3.Zero);
        while (t < 1f)
        {
            if (evaluations >= Budget || !float.IsFinite(phi)) { Unresolved(open ? entry : t); return; }
            var next = MathF.Min(1f, t + MathF.Max(MathF.Abs(phi), Resolution) / length);
            var phiNext = solid.Distance(from + next * d);
            evaluations++;
            if (!float.IsFinite(phiNext)) { Unresolved(open ? entry : t); return; }
            if (phiNext < 0f == inside) { (t, phi) = (next, phiNext); continue; }
            var (low, high, phiHigh) = (t, next, phiNext);
            while ((high - low) * length > Resolution && evaluations < Budget)
            {
                var middle = .5f * (low + high);
                var phiMiddle = solid.Distance(from + middle * d);
                evaluations++;
                if (phiMiddle < 0f == inside) low = middle;
                else (high, phiHigh) = (middle, phiMiddle);
            }
            if ((high - low) * length > Resolution) { Unresolved(open ? entry : low); return; }
            if (inside)
            {
                results.Add(new(c.Index, CrossingKind.Material, 0, entry, high, normal, startsInside));
                open = false;
            }
            else
            {
                _ = solid.Distance(from + high * d, out _, out normal, out _);
                evaluations++;
                (open, entry, startsInside) = (true, high, false);
            }
            inside = !inside;
            (t, phi) = (high, phiHigh);
        }
        if (open) results.Add(new(c.Index, CrossingKind.Material, 0, entry, 1f, normal, startsInside));

        void Unresolved(float start) =>
            results.Add(new(c.Index, CrossingKind.Unresolved, 0, start, 1f, open ? normal : Vector3.Zero, open && startsInside));
    }
}
