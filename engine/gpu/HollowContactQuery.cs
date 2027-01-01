using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Scene-independent f32 hollow feature measurements. Simulation, placement
/// and admission all consume these same distances and normals.</summary>
public static class HollowContactQuery
{
    // Box: 8 vertices + 12 edge minima + 6 faces * (4 crest + 16 rim + 2 generator) = 152.
    // Cylinder: 2 rims + 32 cap samples + 1 axis + 2 * (4 crest + 16 rim) = 75.
    // Sphere: 1 closest surface + 4 end rims * 4 points = 17 (full revolutions: 4).
    // Plane: 5 reference supports + (PlaneMeridians − 1) meridian supports = 20.
    public const int Capacity = 152;
    public const float PlacementSlop = 1e-4f;
    private const float EdgeFaceAlignment = .98f, SideAlignment = .19899749f;
    private const int RimSamples = 16, RimSteps = 36;
    private readonly record struct CurveSample(float Distance, float Derivative, bool HasTangent);
    private interface IDistanceCurve
    {
        float Distance(float s);
        CurveSample Sample(float s);
        float EvaluationScale { get; }
    }
    private static float CoordinateScale(Vector3 value) => MathF.Abs(value.X) + MathF.Abs(value.Y) + MathF.Abs(value.Z);
    private static CurveSample SampleCurve(HollowSolid solid, Vector3 point, Vector3 tangent)
    {
        var distance = solid.Distance(point, out _, out var gradient, out _);
        var length = tangent.Length();
        return length > 0f ? new(distance, Vector3.Dot(gradient, tangent / length), true) : new(distance, 0f, false);
    }
    private ref struct CandidateBuffer
    {
        private readonly Span<HollowContact> data;
        public CandidateBuffer(Span<HollowContact> storage) { data = storage; Count = 0; DeepestWitness = float.PositiveInfinity; }
        public int Count { get; private set; }
        /// <summary>The smallest gap of every hollow-pair surface witness the search found, whatever its normal: how deep the two
        /// solids interpenetrate (Hollow SDF Geometry §3).</summary>
        public float DeepestWitness { get; set; }
        public readonly ref HollowContact this[int index] => ref data[index];
        public void Add(HollowContact contact) { data[Count++] = contact; }
    }

    public static int Measure(HollowPartner partner, HollowSolid hollow, float margin, Span<HollowContact> output)
    {
        if (output.Length < Capacity) throw new ArgumentException("Hollow query scratch is too small.", nameof(output));
        var points = new CandidateBuffer(output);
        Collect(partner, hollow, margin, ref points);
        return points.Count;
    }

    private delegate void PartnerCollector(HollowPartner partner, HollowSolid hollow, float margin, ref CandidateBuffer points);

    /// <summary>The hollow query's partner table, one collector per <see cref="ColliderShapeKind"/>: every kind whose geometry row has a
    /// hollow profile meets another hollow solid through the surface-witness search, so the hollow set has one source.</summary>
    private static readonly PartnerCollector[] Collectors = PartnerCollectors();

    private static PartnerCollector[] PartnerCollectors()
    {
        var collectors = new PartnerCollector[(int)ColliderShapeKind.Frustum + 1];
        collectors[(int)ColliderShapeKind.Sphere] = Sphere;
        collectors[(int)ColliderShapeKind.Box] = CollideBoxHollow;
        collectors[(int)ColliderShapeKind.Plane] = CollidePlaneHollow;
        collectors[(int)ColliderShapeKind.Cylinder] = CollideCylinderHollow;
        for (var kind = 0; kind < collectors.Length; kind++)
            if (ShapeGeometry.Row((ColliderShapeKind)kind).Profile is not null) collectors[kind] = CollideHollowPartner;
        return collectors;
    }

    private static void Collect(HollowPartner partner, HollowSolid hollow, float margin, ref CandidateBuffer points)
    {
        if ((uint)partner.Shape >= (uint)Collectors.Length) throw new ArgumentException("Unsupported hollow partner.", nameof(partner));
        Collectors[(int)partner.Shape](partner, hollow, margin, ref points);
    }

    private static void CollideHollowPartner(HollowPartner partner, HollowSolid hollow, float margin, ref CandidateBuffer points) =>
        CollideHollowPair(ShapeGeometry.Solid(partner), hollow, margin, ref points);

    /// <summary>Admission's and the placement composer's measure (Hollow SDF Geometry §3): the pair overlaps when a point of one surface lies
    /// deeper than the slop in the other's material. The surfaces themselves are searched (<see cref="MaterialOverlapQuery"/>), because
    /// parts that pass through each other may have no corner, edge or rim there; an overlap too small for that search is found among the
    /// narrowphase's contact candidates, or among a hollow pair's surface witnesses whatever their normal. A witness's normal decides only
    /// whether it pushes at runtime, never how deep the solids interpenetrate. A sphere's distance and a plane's supports are exact.</summary>
    public static bool Overlaps(HollowPartner partner, HollowSolid hollow, float slop)
    {
        if (partner.Shape is not (ColliderShapeKind.Sphere or ColliderShapeKind.Plane))
        {
            var shape = new HollowPartner(hollow.Kind, hollow.Position, hollow.X, hollow.Y, hollow.Z, hollow.Radius, hollow.LaneX, hollow.LaneY, hollow.LaneZ);
            if (MaterialOverlapQuery.Parted(partner, shape, slop)) return false;
            if (MaterialOverlapQuery.SurfaceIn(shape, partner, slop) || MaterialOverlapQuery.SurfaceIn(partner, shape, slop)) return true;
        }
        Span<HollowContact> contacts = stackalloc HollowContact[Capacity];
        var points = new CandidateBuffer(contacts);
        Collect(partner, hollow, 0f, ref points);
        if (points.DeepestWitness < -slop) return true;
        for (var i = 0; i < points.Count; i++)
            if (points[i].Gap < -slop)
                return true;
        return false;
    }

    private static void Sphere(HollowPartner sphere, HollowSolid hollow, float margin, ref CandidateBuffer points)
    {
        var distance = hollow.Distance(sphere.Position, out var surface, out var outward, out var on);
        var gap = distance - sphere.Radius;

        if (hollow.Annular && !hollow.Full)
        {
            // A bare segment mouth is an annulus. At its axis an oversized sphere
            // meets a circle of equally close points, not one arbitrary meridian.
            Span<(Vector3 Centre, Vector3 Normal, float Radius)> rims = stackalloc (Vector3, Vector3, float)[4];
            var count = hollow.Rims(rims);
            for (var r = 0; r < count; r++)
            {
                var (centre, axis, radius) = rims[r];
                var ownRim = RadialUnit(hollow.Y, axis, hollow.X);
                var across = Vector3.Cross(axis, ownRim);
                for (var k = 0; k < 4; k++)
                {
                    var e = k switch { 0 => ownRim, 1 => across, 2 => -ownRim, _ => -across };
                    var point = centre + radius * e;
                    var delta = sphere.Position - point;
                    var length = delta.Length();
                    if (length <= 1e-9f) continue;
                    AddHollowCandidate(ref points, 0, delta / length, point, length - sphere.Radius,
                        Feature(HollowFeature.RimPoint, 4 * r + k), HollowContactSupport.Material, margin);
                }
            }
            AddHollowCandidate(ref points, 0, outward, surface, gap,
                Feature(HollowFeature.Surface, (int)on), HollowContactSupport.Material, margin);
            return;
        }
        if (gap <= margin) points.Add(new(outward, surface, gap, Feature(HollowFeature.Surface, (int)on), HollowContactSupport.Material));
        var own = hollow.RadialUnit(sphere.Position - hollow.Position, hollow.X);
        var quarter = Vector3.Cross(hollow.Y, own);
        for (var k = 1; k < 4; k++)
        {
            var e = k switch { 1 => quarter, 2 => -own, _ => -quarter };
            var meridian = hollow.MeridianDistance(sphere.Position, e, out var point, out var normal) - sphere.Radius;
            if (meridian <= margin) points.Add(new(normal, point, meridian, Feature(HollowFeature.RimPoint, k), HollowContactSupport.Material));
        }
    }

    private static Vector3 BoxVertex(HollowPartner box, float x, float y, float z) =>
        box.Position + x * box.Hx * box.U0 + y * box.Hy * box.U1 + z * box.Hz * box.U2;

    private static Vector3 RadialUnit(Vector3 v, Vector3 axis, Vector3 reference)
    {
        var radial = v - Vector3.Dot(v, axis) * axis;
        if (!(radial.Length() > 1e-3f * v.Length())) radial = reference - Vector3.Dot(reference, axis) * axis;
        radial -= Vector3.Dot(radial, axis) * axis;
        var length = radial.Length();
        return length > 1e-6f ? radial / length : reference;
    }

    private static void ClipSlab(float p, float d, float limit, ref float t0, ref float t1)
    {
        if (MathF.Abs(d) < 1e-12f)
        {
            if (MathF.Abs(p) > limit) { t0 = 1f; t1 = 0f; }
            return;
        }
        var ta = (-limit - p) / d;
        var tb = (limit - p) / d;
        if (ta > tb) (ta, tb) = (tb, ta);
        t0 = MathF.Max(t0, ta);
        t1 = MathF.Min(t1, tb);
    }


    private enum HollowFeature
    {
        Surface = 17,
        PartnerVertex = 18,
        PartnerEdge = 19,
        PartnerRim = 20,
        PartnerSide = 21,
        Support = 22,
        Generator = 23,
        RimPoint = 24
    }

    private static int Feature(HollowFeature kind, int detail) => ((int)kind << 12) | detail;

    private readonly struct HollowCurve(HollowSolid hollow, Vector3 start, Vector3 length) : IDistanceCurve
    {
        public float Distance(float s) => hollow.Distance(start + s * length);
        public CurveSample Sample(float s) => SampleCurve(hollow, start + s * length, length);
        public float EvaluationScale => hollow.Reach + CoordinateScale(hollow.Position) + CoordinateScale(start) + CoordinateScale(length);
    }

    private readonly struct HollowRimCurve(HollowSolid hollow, Vector3 centre, Vector3 u, Vector3 v, float radius) : IDistanceCurve
    {
        public float Distance(float s) => hollow.Distance(centre + radius * (MathF.Cos(s) * u + MathF.Sin(s) * v));
        public CurveSample Sample(float s) => SampleCurve(hollow,
            centre + radius * (MathF.Cos(s) * u + MathF.Sin(s) * v), radius * (-MathF.Sin(s) * u + MathF.Cos(s) * v));
        public float EvaluationScale => hollow.Reach + CoordinateScale(hollow.Position) + CoordinateScale(centre) + radius;
    }

    internal static float CylinderDistance(HollowPartner c, Vector3 p, out Vector3 surface, out Vector3 outward)
    {
        var a = c.U1;
        var d = p - c.Position;
        var y = Vector3.Dot(d, a);
        var q = d - y * a;
        var rho = q.Length();
        var radial = rho > 1e-6f ? q / rho : c.U0;
        var dy = MathF.Abs(y) - c.Hy;
        var dr = rho - c.Radius;
        var cap = y >= 0f ? a : -a;
        if (dy > 0f || dr > 0f)
        {
            surface = c.Position + Math.Clamp(y, -c.Hy, c.Hy) * a + MathF.Min(rho, c.Radius) * radial;
            var diff = p - surface;
            var dist = diff.Length();
            outward = dist > 1e-9f ? diff / dist : dr > dy ? radial : cap;
            return dist;
        }
        if (dr > dy)
        {
            surface = c.Position + y * a + c.Radius * radial;
            outward = radial;
            return dr;
        }
        surface = p + (-dy) * cap;
        outward = cap;
        return dy;
    }

    /// <summary><paramref name="samples"/> is the number of points the refinement measured.</summary>
    private static float RefineMinimum<T>(in T curve, float lo, float hi, int steps, out int samples) where T : struct, IDistanceCurve
    {
        // Four unit roundoffs times the finite geometry/arithmetic scale is a practical
        // distance-plateau tie window, independent of contact slop or acceptance bounds.
        var window = (4f / 16777216f) * curve.EvaluationScale;
        var best = lo;
        var first = curve.Sample(lo);
        var minimum = first.Distance;
        var bestDistance = first.Distance;
        var bestDerivative = first.HasTangent ? MathF.Abs(first.Derivative) : float.PositiveInfinity;
        Consider(hi, curve.Sample(hi));
        samples = 4;
        for (var step = 0; step < steps; step++)
        {
            var middle = lo + .5f * (hi - lo);
            if (!(lo < middle && middle < hi)) break;
            var sample = curve.Sample(middle);
            samples++;
            Consider(middle, sample);
            if (!sample.HasTangent || sample.Derivative == 0f) break;
            if (sample.Derivative < 0f) lo = middle;
            else hi = middle;
        }
        Consider(lo, curve.Sample(lo));
        Consider(hi, curve.Sample(hi));
        return best;

        void Consider(float parameter, CurveSample sample)
        {
            minimum = MathF.Min(minimum, sample.Distance);
            var derivative = sample.HasTangent ? MathF.Abs(sample.Derivative) : float.PositiveInfinity;
            if (bestDistance > minimum + window || sample.Distance <= minimum + window &&
                (derivative < bestDerivative || derivative == bestDerivative && parameter < best))
            {
                best = parameter; bestDistance = sample.Distance; bestDerivative = derivative;
            }
        }
    }

    // ---- a box or cylinder (A) against a hollow collider (B) ----
    // The contact set is assembled from two kinds of candidate, each measured exactly:
    // - the partner's features against the hollow's signed distance: a box's vertices and its edges' minima, a cylinder's two rims'
    //   minima and its axis's interior minimum less its radius (there the distance's gradient is perpendicular to the axis, so the
    //   nearest hollow point lies radially off it and the side's generator meets it);
    // - the hollow's features against the partner's signed distance: the hollow's support point toward each partner face (a box face, a
    //   cylinder cap), a tube's outer generator clipped to a box face it lies along, and each rim circle's deepest point toward a face
    //   (four points of a circle lying in the face's plane).
    // Candidates within the margin are kept once each (points within 1 mm merge to the deeper) and reduced to four by the side rule: the
    // deepest, the farthest-apart pair, then the deepest of the rest. Every count is fixed: no convergence test.

    private const int HollowSegmentSamples = 8;
    private const int HollowSegmentSteps = 36;
    private const float HollowMerge = 1e-3f;

    /// <summary>The parameter in [lo, hi] minimising a curve that need not be unimodal (a segment may cross a bore): the best of fixed
    /// samples, refined in its bracket by bounded analytic stationarity steps.</summary>
    private static float BracketedMinimum<T>(in T curve, int samples, int steps, float lo, float hi) where T : struct, IDistanceCurve
    {
        var step = (hi - lo) / samples;
        var best = lo;
        var bestDistance = float.PositiveInfinity;
        for (var k = 0; k <= samples; k++)
        {
            var s = lo + k * step;
            var distance = curve.Distance(s);
            if (distance < bestDistance) { bestDistance = distance; best = s; }
        }
        return RefineMinimum(in curve, MathF.Max(lo, best - step), MathF.Min(hi, best + step), steps, out _);
    }

    private static void AddHollowCandidate(ref CandidateBuffer points, int first, Vector3 n,
        Vector3 p, float gap, int feature, HollowContactSupport supportA, float margin)
    {
        if (!(gap <= margin) || !float.IsFinite(gap)) return;
        for (var i = first; i < points.Count; i++)
        {
            if ((points[i].Point - p).LengthSquared() > HollowMerge * HollowMerge) continue;
            if (gap < points[i].Gap) points[i] = new HollowContact(n, p, gap, feature, supportA);
            return;
        }
        points.Add(new HollowContact(n, p, gap, feature, supportA));
    }

    /// <summary>The signed distance from p to the box, its closest surface point and the unit direction leaving the box there.</summary>
    internal static float BoxDistance(HollowPartner box, Vector3 p, out Vector3 surface, out Vector3 outward)
    {
        var d = p - box.Position;
        ReadOnlySpan<Vector3> axes = [box.U0, box.U1, box.U2];
        ReadOnlySpan<float> extents = [box.Hx, box.Hy, box.Hz];
        var clamped = box.Position;
        var deepest = float.NegativeInfinity;
        var exit = box.U0;
        var outside = 0;
        var excess = Vector3.Zero;
        var squared = 0f;
        for (var i = 0; i < 3; i++)
        {
            var l = Vector3.Dot(d, axes[i]);
            clamped += Math.Clamp(l, -extents[i], extents[i]) * axes[i];
            var q = MathF.Abs(l) - extents[i];
            if (q > 0f)
            {
                outside++;
                squared += q * q;
                excess += (l >= 0f ? q : -q) * axes[i];
            }
            if (q > deepest) { deepest = q; exit = l >= 0f ? axes[i] : -axes[i]; }
        }
        if (outside > 0)
        {
            surface = clamped;
            var distance = MathF.Sqrt(squared);
            outward = outside == 1 ? exit : excess / distance;
            return distance;
        }
        outward = exit;
        surface = p - deepest * exit;
        return deepest;
    }

    /// <summary>A hollow feature point measured against the partner's own signed distance: the contact normal leaves the hollow into
    /// the partner (minus the partner's outward direction there), through the partner kind's distance column; a point on the round side
    /// of a kind whose row rolls there on its axis (a cylinder's curved side) has axis support.</summary>
    private static void AddPartnerMeasured(ref CandidateBuffer points, int first, HollowPartner partner, Vector3 onHollow,
        int feature, float margin)
    {
        var row = ShapeGeometry.Row(partner.Shape);
        var gap = row.SurfaceDistance(partner, onHollow, out var surface, out var outward);
        var support = row.RoundSideOnAxis && MathF.Abs(Vector3.Dot(outward, partner.U1)) <= SideAlignment
            ? HollowContactSupport.Axis : HollowContactSupport.Material;
        AddHollowCandidate(ref points, first, -outward, (onHollow + surface) * 0.5f, gap, feature, support, margin);
    }

    /// <summary>A partner point (an axis point when <paramref name="lessRadius"/> is the cylinder's radius) measured against the
    /// hollow's signed distance.</summary>
    private static void AddHollowMeasured(ref CandidateBuffer points, int first, in HollowSolid hollow, Vector3 onPartner, float lessRadius, int feature, HollowContactSupport supportA, float margin)
    {
        var distance = hollow.Distance(onPartner, out var surface, out var outward, out _);
        AddHollowCandidate(ref points, first, outward, (onPartner - lessRadius * outward + surface) * 0.5f,
            distance - lessRadius, feature, supportA, margin);
    }

    /// <summary>A partner face (centre, outward unit normal) against the hollow's support point toward it and each rim circle's deepest
    /// point toward it (four points of a circle lying in the face's plane), all measured by the partner's signed distance.</summary>
    private static void HollowFeaturesOnFace(ref CandidateBuffer points, int first, HollowPartner partner, HollowSolid hollowCollider,
        in HollowSolid hollow, Vector3 faceCentre, Vector3 faceNormal, int faceIndex,
        scoped ReadOnlySpan<(Vector3 Centre, Vector3 Normal, float Radius)> rims, float margin)
    {
        if (hollowCollider.Annular && MathF.Abs(Vector3.Dot(faceNormal, hollow.Y)) >= EdgeFaceAlignment)
        {
            // A face lying along a torus's plane meets its whole crest circle: four points of it (a quarter turn apart from the point
            // under the face's centre, or spread over a segment's sweep), each the centreline point offset by r_o toward the face.
            var offset = faceCentre - hollow.Position;
            var under = MathF.Atan2(Vector3.Dot(offset, hollow.Z), Vector3.Dot(offset, hollow.X));
            for (var k = 0; k < 4; k++)
            {
                var angle = hollow.Full ? under + k * MathF.PI / 2 : k * hollow.LaneZ / 3;
                var radial = MathF.Cos(angle) * hollow.X + MathF.Sin(angle) * hollow.Z;
                var projected = Vector3.Dot(faceNormal, radial) * radial + Vector3.Dot(faceNormal, hollow.Y) * hollow.Y;
                AddPartnerMeasured(ref points, first, partner,
                    hollow.Position + hollow.Radius * radial - hollow.LaneY * Vector3.Normalize(projected),
                    Feature(HollowFeature.Support, (faceIndex << 2) | k), margin);
            }
        }
        else
            AddPartnerMeasured(ref points, first, partner, hollow.SupportNear(-faceNormal, faceCentre),
                Feature(HollowFeature.Support, faceIndex << 2), margin);
        for (var r = 0; r < rims.Length; r++)
        {
            var (centre, normal, radius) = rims[r];
            if (MathF.Abs(Vector3.Dot(normal, faceNormal)) >= EdgeFaceAlignment)
            {
                var reference = RadialUnit(faceCentre - centre, normal, RadialUnit(Vector3.UnitX, normal, Vector3.UnitZ));
                var across = Vector3.Cross(normal, reference);
                for (var k = 0; k < 4; k++)
                    AddPartnerMeasured(ref points, first, partner,
                        centre + radius * (k switch { 0 => reference, 1 => across, 2 => -reference, _ => -across }),
                        Feature(HollowFeature.RimPoint, (faceIndex << 6) | (r << 2) | k), margin);
            }
            else
                AddPartnerMeasured(ref points, first, partner, centre + radius * RadialUnit(-faceNormal, normal, Vector3.Zero),
                    Feature(HollowFeature.RimPoint, (faceIndex << 6) | (r << 2)), margin);
        }
    }

    /// <summary>The rounding of a distance between things whose sizes and coordinates add up to <paramref name="scale"/> (m).</summary>
    private static float DistanceRounding(float scale) => 64f / 16777216f * scale;

    /// <summary>Whether the edge that runs from <paramref name="start"/> by <paramref name="length"/> is farther than
    /// <paramref name="gap"/> from everything within <paramref name="reach"/> of <paramref name="centre"/>, by more than rounding. A solid
    /// inside that ball is no nearer to the edge than the ball is, so the edge's search is spared
    /// (Hollow SDF Geometry §3, Far edges).</summary>
    internal static bool EdgeBeyond(Vector3 start, Vector3 length, Vector3 centre, float reach, float gap)
    {
        var along = Math.Clamp(Vector3.Dot(centre - start, length) / length.LengthSquared(), 0f, 1f);
        return Vector3.Distance(start + along * length, centre) >
            reach + gap + DistanceRounding(reach + CoordinateScale(centre) + CoordinateScale(start) + CoordinateScale(length));
    }

    /// <summary>A box (A) against a hollow collider (B): the box's vertices and edge minima against the hollow's signed distance, and
    /// the hollow's support, generator and rim points toward each box face against the box's.</summary>
    private static void CollideBoxHollow(HollowPartner box, HollowSolid hollowCollider, float margin, ref CandidateBuffer outList)
    {
        var hollow = hollowCollider;
        if (BoxDistance(box, hollow.Position, out _, out _) > hollow.Reach + margin + DistanceRounding(hollow.Reach + box.Hx + box.Hy + box.Hz +
            CoordinateScale(box.Position) + CoordinateScale(hollow.Position))) return;
        var first = outList.Count;

        Span<Vector3> vertices = stackalloc Vector3[8];
        for (var v = 0; v < 8; v++)
        {
            vertices[v] = BoxVertex(box, (v & 1) != 0 ? 1f : -1f, (v & 2) != 0 ? 1f : -1f, (v & 4) != 0 ? 1f : -1f);
            AddHollowMeasured(ref outList, first, hollow, vertices[v], 0f, Feature(HollowFeature.PartnerVertex, v),
                HollowContactSupport.Material, margin);
        }
        var edge = 0;
        for (var v = 0; v < 8; v++)
            for (var bit = 1; bit < 8; bit <<= 1)
            {
                if ((v & bit) != 0) continue;
                var start = vertices[v];
                var length = vertices[v | bit] - start;
                if (EdgeBeyond(start, length, hollow.Position, hollow.Reach, margin)) { edge++; continue; }
                var s = BracketedMinimum(new HollowCurve(hollow, start, length), HollowSegmentSamples, HollowSegmentSteps, 0f, 1f);
                if (s > 1e-3f && s < 1f - 1e-3f)
                {
                    var point = start + s * length;
                    var gap = hollow.Distance(point, out var surface, out var outward, out var on);
                    var emit = true;
                    if (hollow.SmoothClosestWall(point, surface, on))
                    {
                        // Smooth interior edge stationarity: the normal is orthogonal
                        // to the admitted edge axis. Junctions retain their feature cone.
                        var tangent = bit == 1 ? box.U0 : bit == 2 ? box.U1 : box.U2;
                        var perpendicular = outward - Vector3.Dot(outward, tangent) * tangent;
                        var magnitude = perpendicular.Length();
                        emit = magnitude > 0f;
                        if (emit) outward = perpendicular / magnitude;
                    }
                    if (emit)
                        AddHollowCandidate(ref outList, first, outward, (point + surface) * .5f,
                            gap, Feature(HollowFeature.PartnerEdge, edge), HollowContactSupport.Material, margin);
                }
                edge++;
            }

        Span<(Vector3, Vector3, float)> rims = stackalloc (Vector3, Vector3, float)[4];
        var rimCount = hollow.Rims(rims);
        ReadOnlySpan<Vector3> axes = [box.U0, box.U1, box.U2];
        ReadOnlySpan<float> extents = [box.Hx, box.Hy, box.Hz];
        for (var i = 0; i < 3; i++)
            for (var side = 0; side < 2; side++)
            {
                var faceNormal = (side == 0 ? 1f : -1f) * axes[i];
                var faceCentre = box.Position + extents[i] * faceNormal;
                var faceIndex = 2 * i + side;
                HollowFeaturesOnFace(ref outList, first, box, hollowCollider, hollow, faceCentre, faceNormal, faceIndex, rims[..rimCount], margin);
                // A tube lying along the face meets it on a generator: its two ends clipped to the face.
                if (hollowCollider.Kind != ColliderShapeKind.Tube || MathF.Abs(Vector3.Dot(faceNormal, hollow.Y)) > SideAlignment) continue;
                var radial = RadialUnit(-faceNormal, hollow.Y, hollow.X);
                var start = hollow.Position - hollow.LaneY * hollow.Y + hollow.Radius * radial;
                var length = 2f * hollow.LaneY * hollow.Y;
                float t0 = 0f, t1 = 1f;
                for (var k = 1; k < 3; k++)
                {
                    var axis = axes[(i + k) % 3];
                    ClipSlab(Vector3.Dot(start - faceCentre, axis), Vector3.Dot(length, axis), extents[(i + k) % 3], ref t0, ref t1);
                }
                if (t0 > t1) continue;
                AddPartnerMeasured(ref outList, first, box, start + t0 * length, Feature(HollowFeature.Generator, 2 * faceIndex), margin);
                AddPartnerMeasured(ref outList, first, box, start + t1 * length, Feature(HollowFeature.Generator, 2 * faceIndex + 1), margin);
            }

    }

    /// <summary>A cylinder (A) against a hollow collider (B): each rim's nearest point and the axis's interior minimum (a side contact
    /// on the axis support) against the hollow's signed distance, and the hollow's support and rim points toward each cap against the
    /// cylinder's.</summary>
    private static void CollideCylinderHollow(HollowPartner cyl, HollowSolid hollowCollider, float margin, ref CandidateBuffer outList)
    {
        var hollow = hollowCollider;
        var reach = hollow.Reach + MathF.Sqrt(cyl.Radius * cyl.Radius + cyl.Hy * cyl.Hy) + margin;
        if ((cyl.Position - hollow.Position).LengthSquared() > reach * reach) return;
        var first = outList.Count;
        var a = cyl.U1;

        const float step = 2f * MathF.PI / RimSamples;
        Span<float> rimGap = stackalloc float[2];
        for (var s = 0; s < 2; s++)
        {
            var centre = cyl.Position + (s == 0 ? cyl.Hy : -cyl.Hy) * a;
            var curve = new HollowRimCurve(hollow, centre, cyl.U0, cyl.U2, cyl.Radius);
            var bestAngle = 0f;
            var bestDistance = float.PositiveInfinity;
            for (var k = 0; k < RimSamples; k++)
            {
                var distance = curve.Distance(k * step);
                if (distance < bestDistance) { bestDistance = distance; bestAngle = k * step; }
            }
            var angle = RefineMinimum(in curve, bestAngle - step, bestAngle + step, RimSteps, out _);
            var onRim = centre + cyl.Radius * (MathF.Cos(angle) * cyl.U0 + MathF.Sin(angle) * cyl.U2);
            rimGap[s] = hollow.Distance(onRim, out _, out var normal, out _);
            // A rim point whose normal lies within the side tolerance of the axis's perpendicular plane is an end of the side's
            // generator (as on the bench): it rolls on the axis support.
            // A cap facing a flat hollow end needs an area of support. Its fixed
            // features also retain their identities under tiny resting tilts.
            var capSamples = 0;
            for (var k = 0; k < RimSamples; k++)
            {
                var sample = centre + cyl.Radius * (MathF.Cos(k * step) * cyl.U0 + MathF.Sin(k * step) * cyl.U2);
                var sampleGap = hollow.Distance(sample, out _, out var sampleNormal, out _);
                if (sampleGap > margin || MathF.Abs(Vector3.Dot(sampleNormal, a)) < EdgeFaceAlignment) continue;
                AddHollowMeasured(ref outList, first, hollow, sample, 0f,
                    Feature(HollowFeature.PartnerRim, 2 + s * RimSamples + k), HollowContactSupport.Material, margin);
                capSamples++;
            }
            // When the whole cap rim is present the minimum is redundant; on a
            // flat face its arbitrary angle moves while its cached identity does
            // not. Partial rims and side generators still need their minimum.
            if (capSamples < RimSamples)
                AddHollowMeasured(ref outList, first, hollow, onRim, 0f, Feature(HollowFeature.PartnerRim, s),
                    MathF.Abs(Vector3.Dot(normal, a)) <= SideAlignment ? HollowContactSupport.Axis : HollowContactSupport.Material, margin);

        }

        var axisStart = cyl.Position - cyl.Hy * a;
        var axisLength = 2f * cyl.Hy * a;
        var along = BracketedMinimum(new HollowCurve(hollow, axisStart, axisLength), HollowSegmentSamples, HollowSegmentSteps, 0f, 1f);
        if (along > 1e-3f && along < 1f - 1e-3f)
        {
            var onAxis = axisStart + along * axisLength;
            var middle = hollow.Distance(onAxis, out _, out var outward, out _) - cyl.Radius;
            // The side meets the hollow between its rims when the nearest hollow point lies radially off the axis (within the side
            // tolerance) and nearer than both rims' points by more than the merge distance; along a side lying parallel to the
            // hollow's wall the rims' points already hold the line (its interior minimum is then flat and arbitrary).
            if (MathF.Abs(Vector3.Dot(outward, a)) <= SideAlignment && middle < MathF.Min(rimGap[0], rimGap[1]) - HollowMerge)
                AddHollowMeasured(ref outList, first, hollow, onAxis, cyl.Radius, Feature(HollowFeature.PartnerSide, 0),
                    HollowContactSupport.Axis, margin);
        }

        Span<(Vector3, Vector3, float)> rims = stackalloc (Vector3, Vector3, float)[4];
        var rimCount = hollow.Rims(rims);
        for (var s = 0; s < 2; s++)
        {
            var capNormal = (s == 0 ? 1f : -1f) * a;
            HollowFeaturesOnFace(ref outList, first, cyl, hollowCollider, hollow, cyl.Position + cyl.Hy * capNormal, capNormal, s,
                rims[..rimCount], margin);
        }

    }


    /// <summary>Signed distance to an actual collider surface, shared by contact and rigid-union feature ownership.</summary>
    public static float SurfaceDistance(HollowPartner shape, Vector3 point, out Vector3 surface, out Vector3 outward) =>
        ShapeGeometry.Row(shape.Shape).SurfaceDistance(shape, point, out surface, out outward);

    internal static float SphereDistance(HollowPartner shape, Vector3 point, out Vector3 surface, out Vector3 outward)
    {
        var delta = point - shape.Position;
        var length = delta.Length();
        outward = length > 1e-9f ? delta / length : shape.U0;
        surface = shape.Position + shape.Radius * outward;
        return length - shape.Radius;
    }

    // Each grid minimum runs two descents (u first, v first) of two passes each: the four passes of one descent, split between the
    // orders.
    private const int SurfacePartitions = 32, CoordinatePasses = 2, SurfaceSteps = 36;

    private readonly struct SurfaceCurve(HollowSolid source, HollowSolid target, int face, float fixedValue, bool alongU) : IDistanceCurve
    {
        public float Distance(float s) => target.Distance(source.SurfacePoint(face,
            alongU ? s : fixedValue, alongU ? fixedValue : s));
        public CurveSample Sample(float s)
        {
            var u = alongU ? s : fixedValue; var v = alongU ? fixedValue : s;
            return SampleCurve(target, source.SurfacePoint(face, u, v), source.SurfaceTangent(face, u, v, alongU));
        }
        public float EvaluationScale => source.Reach + target.Reach + CoordinateScale(source.Position) + CoordinateScale(target.Position);
    }

    private static void CollideHollowPair(HollowSolid partner, HollowSolid hollow, float margin, ref CandidateBuffer points)
    {
        var reach = partner.Reach + hollow.Reach + margin;
        if (Vector3.DistanceSquared(partner.Position, hollow.Position) > reach * reach) return;
        if (BoundsAreSeparated(partner, hollow, margin)) return;
        SurfaceWitnesses(partner, hollow, false, margin, ref points);
        SurfaceWitnesses(hollow, partner, true, margin, ref points);
    }

    private static bool BoundsAreSeparated(HollowSolid a, HollowSolid b, float margin)
    {
        a.Bounds(out var minA, out var maxA);
        b.Bounds(out var minB, out var maxB);
        var extentA = (maxA - minA) * .5f;
        var extentB = (maxB - minB) * .5f;
        var scale = CoordinateScale(a.Position) + CoordinateScale(b.Position)
            + CoordinateScale(extentA) + CoordinateScale(extentB);
        var threshold = margin + CuriousContraptions.Abstractions.PhysicalTolerance.ContactSeparationMetres;
        // The uncapped reconstruction estimate determines eligibility; uncertain pairs retain the full query.
        if (!float.IsFinite(scale) || !float.IsFinite(threshold) ||
            !Finite(minA) || !Finite(maxA) || !Finite(minB) || !Finite(maxB) ||
            (64f / 16777216f) * scale > CuriousContraptions.Abstractions.PhysicalTolerance.ContactSeparationMetres)
            return false;
        var gap = Vector3.Max(minA - maxB, minB - maxA);
        return (gap.X > 0f && gap.X > threshold) || (gap.Y > 0f && gap.Y > threshold) ||
            (gap.Z > 0f && gap.Z > threshold);

        static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static bool InIncidentCone(Vector3 direction, ReadOnlySpan<Vector3> generators, ReadOnlySpan<float> allowances)
    {
        for (var i = 0; i < generators.Length; i++)
        {
            var ray = MathF.Max(0f, Vector3.Dot(direction, generators[i])) * generators[i];
            if (Within(ray, direction, allowances[i])) return true;
            for (var j = i + 1; j < generators.Length; j++)
            {
                var cosine = Vector3.Dot(generators[i], generators[j]);
                var perpendicular = generators[j] - cosine * generators[i];
                var sine = perpendicular.Length();
                if (!(sine > 0f)) continue;
                perpendicular /= sine;
                var x = Vector3.Dot(direction, generators[i]);
                var y = Vector3.Dot(direction, perpendicular);
                var beta = y / sine;
                var alpha = x - beta * cosine;
                if (!(alpha >= 0f && beta >= 0f) || !float.IsFinite(alpha + beta)) continue;
                var projection = x * generators[i] + y * perpendicular;
                if (Within(projection, direction, MathF.Max(allowances[i], allowances[j]))) return true;
            }
        }
        return false;

        static bool Within(Vector3 projected, Vector3 direction, float allowance)
        {
            var length = projected.Length();
            if (!(length > 0f) || !float.IsFinite(length)) return false;
            var difference = Vector3.Abs(direction - projected / length);
            return difference.LengthSquared() <= allowance * allowance;
        }
    }

    private static void ConsiderConeDirection(Vector3 candidate, Vector3 original, ReadOnlySpan<Vector3> source,
        ReadOnlySpan<Vector3> target, ReadOnlySpan<float> sourceAllowances, ReadOnlySpan<float> targetAllowances, Vector3 separation, float gap, float window, ref Vector3 chosen, ref float score)
    {
        var length = candidate.Length();
        if (!(length > 0f) || !float.IsFinite(length)) return;
        candidate /= length;
        if (!InIncidentCone(-candidate, source, sourceAllowances) || !InIncidentCone(candidate, target, targetAllowances) ||
            MathF.Abs(Vector3.Dot(separation, candidate) - gap) > window) return;
        var alignment = Vector3.Dot(candidate, original);
        var earlier = candidate.X < chosen.X || (candidate.X == chosen.X &&
            (candidate.Y < chosen.Y || (candidate.Y == chosen.Y && candidate.Z < chosen.Z)));
        if (alignment > score || (alignment == score && earlier)) { chosen = candidate; score = alignment; }
    }

    /// <summary>A supporting direction belongs to both incident normal cones. Co-oriented
    /// flat planes do not provide an opposing constraint, including at coincident ends.</summary>
    private static bool IncidentContactNormal(HollowSolid source, HollowSolid target, Vector3 witness,
        Vector3 onTarget, float gap, ref Vector3 normal)
    {
        var scale = MathF.Max(MathF.Max(CoordinateScale(source.Position) + source.Reach,
            CoordinateScale(target.Position) + target.Reach), MathF.Max(CoordinateScale(witness), CoordinateScale(onTarget)));
        var window = (4f / 16777216f) * scale;
        Span<Vector3> a = stackalloc Vector3[4];
        Span<Vector3> b = stackalloc Vector3[4];
        Span<float> sourceAllowances = stackalloc float[4];
        Span<float> targetAllowances = stackalloc float[4];
        var na = source.IncidentNormals(witness, window, a, sourceAllowances);
        var nb = target.IncidentNormals(onTarget, window, b, targetAllowances);
        var ga = a[..na]; var gb = b[..nb];
        var separation = witness - onTarget;
        var chosen = Vector3.Zero;
        var score = float.NegativeInfinity;
        ConsiderConeDirection(normal, normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
        for (var i = 0; i < na; i++)
        {
            ConsiderConeDirection(-a[i], normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
            for (var j = 0; j < nb; j++)
                ConsiderConeDirection(b[j] - a[i], normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
        }
        for (var j = 0; j < nb; j++)
            ConsiderConeDirection(b[j], normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
        for (var i = 0; i < na; i++)
            for (var j = i + 1; j < na; j++)
                for (var k = 0; k < nb; k++)
                    for (var l = k + 1; l < nb; l++)
                    {
                        var line = Vector3.Cross(Vector3.Cross(a[i], a[j]), Vector3.Cross(b[k], b[l]));
                        ConsiderConeDirection(line, normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
                        ConsiderConeDirection(-line, normal, ga, gb, sourceAllowances[..na], targetAllowances[..nb], separation, gap, window, ref chosen, ref score);
                    }
        if (!float.IsFinite(score)) return false;
        normal = chosen;
        return true;
    }

    private static void SupportingFeaturePairs(HollowSolid source, HollowSolid target, Vector3 witness, float margin,
        ref Vector3 chosenNormal, ref Vector3 chosenPoint, ref float chosenGap)
    {
        var distance = target.Distance(witness);
        Span<float> distances = stackalloc float[4];
        Span<Vector3> normals = stackalloc Vector3[4];
        Span<Vector3> surfaces = stackalloc Vector3[4];
        target.FeatureProjections(witness, distances, normals, surfaces);
        for (var feature = 0; feature < 4; feature++)
        {
            if (!(distances[feature] <= margin + MathF.Abs(distance))) continue;
            var normal = normals[feature];
            var gap = Vector3.Dot(witness - surfaces[feature], normal) < 0f ? -distances[feature] : distances[feature];
            // A feature deeper than the target's own distance at the witness (beyond the contact allowance) is a far face of the solid,
            // across its wall from the witness's nearest surface: it is no push-out direction (Hollow SDF Geometry §3).
            if (gap > margin || gap < distance - CuriousContraptions.Abstractions.PhysicalTolerance.ContactSeparationMetres ||
                !IncidentContactNormal(source, target, witness, surfaces[feature], gap, ref normal)) continue;
            var point = (witness + surfaces[feature]) * .5f;
            var earlier = point.X < chosenPoint.X || (point.X == chosenPoint.X &&
                (point.Y < chosenPoint.Y || (point.Y == chosenPoint.Y && point.Z < chosenPoint.Z)));
            if (gap < chosenGap || (gap == chosenGap && earlier))
            { chosenNormal = normal; chosenPoint = point; chosenGap = gap; }
        }
    }

    [ThreadStatic] private static long searchDistances;

    /// <summary>The distances the surface search has measured on this thread since it started, on its grids and in refining their minima; a
    /// reader takes the difference over the calls it measures.</summary>
    public static long SearchDistances => searchDistances;

    private static void SurfaceWitnesses(HollowSolid source, HollowSolid target, bool reverse, float margin, ref CandidateBuffer points)
    {
        const int width = SurfacePartitions + 1;
        Span<float> grid = stackalloc float[width * width];
        Span<Vector2> best = stackalloc Vector2[4];
        Span<float> distances = stackalloc float[4];
        Span<float> supportGaps = stackalloc float[4];
        Span<Vector3> supportNormals = stackalloc Vector3[4];
        Span<Vector3> supportPoints = stackalloc Vector3[4];
        var faces = source.SurfaceCount;
        var measured = 0;
        var shape = new HollowPartner(source.Kind, source.Position, source.X, source.Y, source.Z, source.Radius, source.LaneX, source.LaneY,
            source.LaneZ);
        // The contact allowance, plus the rounding of a distance at these coordinates.
        var allowance = CuriousContraptions.Abstractions.PhysicalTolerance.ContactSeparationMetres +
            DistanceRounding(source.Reach + target.Reach + CoordinateScale(source.Position) + CoordinateScale(target.Position));
        for (var face = 0; face < faces; face++)
        {
            if (source.EmptyFace(face)) continue;
            distances.Fill(float.PositiveInfinity);
            supportGaps.Fill(float.PositiveInfinity);
            supportNormals.Clear(); supportPoints.Clear();
            // How far the distance field can change over one grid cell along u and along v (it changes by at most the length moved).
            var cell = new MaterialSurface(shape, face).DerivativeBounds / SurfacePartitions;
            var limit = margin + allowance + .5f * (cell.X + cell.Y);
            grid.Fill(float.PositiveInfinity);
            MeasureBlock(source, target, face, cell, limit, grid, 0, SurfacePartitions, 0, SurfacePartitions, ref measured);
            for (var i = 0; i <= SurfacePartitions; i++)
                for (var j = 0; j <= SurfacePartitions; j++)
                {
                    if (grid[i * width + j] > limit || !IsSurfaceMinimum(grid, width, i, j)) continue;
                    var loU = (float)Math.Max(0, i - 1) / SurfacePartitions;
                    var hiU = (float)Math.Min(SurfacePartitions, i + 1) / SurfacePartitions;
                    var loV = (float)Math.Max(0, j - 1) / SurfacePartitions;
                    var hiV = (float)Math.Min(SurfacePartitions, j + 1) / SurfacePartitions;
                    if (!MayReach(source, target, face, SurfacePartitions * cell, margin + allowance, loU, hiU, loV, hiV, BracketHalvings,
                        ref measured)) continue;
                    var (at, distance) = DeepestDescent(source, target, face,
                        new Vector2((float)i / SurfacePartitions, (float)j / SurfacePartitions), loU, hiU, loV, hiV, ref measured);
                    var (u, v) = (at.X, at.Y);
                    var sector = Math.Min(3, i / 8);
                    if (distance < distances[sector]) { distances[sector] = distance; best[sector] = new(u, v); }
                    SupportingFeaturePairs(source, target, source.SurfacePoint(face, u, v), margin,
                        ref supportNormals[sector], ref supportPoints[sector], ref supportGaps[sector]);
                    if (loU == 0f) SupportingFeaturePairs(source, target, source.SurfacePoint(face, 0f, v), margin,
                        ref supportNormals[sector], ref supportPoints[sector], ref supportGaps[sector]);
                    if (hiU == 1f) SupportingFeaturePairs(source, target, source.SurfacePoint(face, 1f, v), margin,
                        ref supportNormals[sector], ref supportPoints[sector], ref supportGaps[sector]);
                    if (loV == 0f) SupportingFeaturePairs(source, target, source.SurfacePoint(face, u, 0f), margin,
                        ref supportNormals[sector], ref supportPoints[sector], ref supportGaps[sector]);
                    if (hiV == 1f) SupportingFeaturePairs(source, target, source.SurfacePoint(face, u, 1f), margin,
                        ref supportNormals[sector], ref supportPoints[sector], ref supportGaps[sector]);
                }
            for (var sector = 0; sector < 4; sector++)
            {
                if (!(distances[sector] <= margin)) continue;
                var witness = source.SurfacePoint(face, best[sector].X, best[sector].Y);
                var gap = target.Distance(witness, out var onTarget, out var normal, out _);
                // Every witness measures how deep the solids interpenetrate; one with no supporting direction (co-oriented surfaces)
                // does not push.
                points.DeepestWitness = MathF.Min(points.DeepestWitness, gap);
                if (WitnessNormal(source, target, witness, ref normal))
                    AddHollowCandidate(ref points, 0, reverse ? -normal : normal, (witness + onTarget) * .5f, gap,
                        Feature(HollowFeature.Surface, 32 + (reverse ? 16 : 0) + face * 4 + sector),
                        HollowContactSupport.Witness, margin);
                if (supportGaps[sector] <= margin)
                    AddHollowCandidate(ref points, 0, reverse ? -supportNormals[sector] : supportNormals[sector], supportPoints[sector],
                        supportGaps[sector], Feature(HollowFeature.Surface, 64 + (reverse ? 16 : 0) + face * 4 + sector),
                        HollowContactSupport.Material, margin);
            }
        }
        searchDistances += measured;
    }


    /// <summary>A surface witness's normal (Hollow SDF Geometry §3): the direction in the target's incident cone at the witness best
    /// aligned with the source's reversed incident cone there, ties going to the nearest feature's normal. A feature is incident when
    /// it lies within the contact allowance of the nearest, so a witness near a medial crease counts both faces there. The witness
    /// pushes (is a contact candidate) only when that alignment is positive; co-oriented surfaces (coplanar ends side by side) face
    /// away and oppose nothing. Its depth counts for admission either way.</summary>
    private static bool WitnessNormal(HollowSolid source, HollowSolid target, Vector3 witness, ref Vector3 normal)
    {
        const float window = CuriousContraptions.Abstractions.PhysicalTolerance.ContactSeparationMetres;
        Span<Vector3> reversed = stackalloc Vector3[4];
        Span<Vector3> incident = stackalloc Vector3[4];
        Span<float> allowances = stackalloc float[4];
        reversed = reversed[..source.IncidentNormals(witness, window, reversed, allowances)];
        incident = incident[..target.IncidentNormals(witness, window, incident, allowances)];
        for (var i = 0; i < reversed.Length; i++) reversed[i] = -reversed[i];
        var nearest = normal;
        var chosen = nearest;
        var score = float.NegativeInfinity;
        var alignment = float.NegativeInfinity;
        for (var j = 0; j < incident.Length; j++)
            ConsiderWitnessDirection(incident[j], reversed, nearest, ref chosen, ref score, ref alignment);
        for (var i = 0; i < reversed.Length; i++)
            ConsiderWitnessDirection(NearestInCone(reversed[i], incident), reversed, nearest, ref chosen, ref score, ref alignment);
        ConsiderWitnessDirection(NearestInCone(nearest, incident), reversed, nearest, ref chosen, ref score, ref alignment);
        if (!(score > 0f)) return false;
        normal = chosen;
        return true;
    }

    private static void ConsiderWitnessDirection(Vector3 candidate, ReadOnlySpan<Vector3> reversed, Vector3 nearest,
        ref Vector3 chosen, ref float score, ref float alignment)
    {
        var length = candidate.Length();
        if (!(length > 0f) || !float.IsFinite(length)) return;
        candidate /= length;
        var candidateScore = Vector3.Dot(candidate, NearestInCone(candidate, reversed));
        var candidateAlignment = Vector3.Dot(candidate, nearest);
        if (candidateScore > score || (candidateScore == score && candidateAlignment > alignment))
        { chosen = candidate; score = candidateScore; alignment = candidateAlignment; }
    }

    /// <summary>The unit direction in the cone spanned by unit generators (each generator and each pair's wedge) best aligned with a
    /// direction; zero for an empty cone.</summary>
    private static Vector3 NearestInCone(Vector3 direction, ReadOnlySpan<Vector3> generators)
    {
        var best = Vector3.Zero;
        var bestDot = float.NegativeInfinity;
        for (var i = 0; i < generators.Length; i++)
        {
            var dot = Vector3.Dot(direction, generators[i]);
            if (dot > bestDot) { bestDot = dot; best = generators[i]; }
            for (var j = i + 1; j < generators.Length; j++)
            {
                var cosine = Vector3.Dot(generators[i], generators[j]);
                var perpendicular = generators[j] - cosine * generators[i];
                var sine = perpendicular.Length();
                if (!(sine > 0f)) continue;
                perpendicular /= sine;
                var x = Vector3.Dot(direction, generators[i]);
                var y = Vector3.Dot(direction, perpendicular);
                var beta = y / sine;
                if (!(x - beta * cosine >= 0f && beta >= 0f)) continue;
                var projection = x * generators[i] + y * perpendicular;
                var length = projection.Length();
                if (!(length > 0f) || !float.IsFinite(length)) continue;
                dot = Vector3.Dot(direction, projection) / length;
                if (dot > bestDot) { bestDot = dot; best = projection / length; }
            }
        }
        return best;
    }

    /// <summary>Refines one grid minimum (Hollow SDF Geometry §3). A deep minimum lies on the target's medial crease (equidistant from
    /// two of its faces), where descent along one coordinate can stop before the crease's lowest point, so both orders run from the
    /// grid node and the deeper is kept.</summary>
    private static (Vector2 At, float Distance) DeepestDescent(HollowSolid source, HollowSolid target, int face, Vector2 start,
        float loU, float hiU, float loV, float hiV, ref int measured)
    {
        var alongU = Descend(source, target, face, start, true, loU, hiU, loV, hiV, ref measured);
        var alongV = Descend(source, target, face, start, false, loU, hiU, loV, hiV, ref measured);
        var distanceU = target.Distance(source.SurfacePoint(face, alongU.X, alongU.Y));
        var distanceV = target.Distance(source.SurfacePoint(face, alongV.X, alongV.Y));
        measured += 2;
        return distanceV < distanceU ? (alongV, distanceV) : (alongU, distanceU);
    }

    /// <summary>Coordinate descent on one face from a grid node within its one-cell bracket: <see cref="CoordinatePasses"/> passes,
    /// each refining u then v (or v then u).</summary>
    private static Vector2 Descend(HollowSolid source, HollowSolid target, int face, Vector2 start, bool uFirst,
        float loU, float hiU, float loV, float hiV, ref int measured)
    {
        var (u, v) = (start.X, start.Y);
        for (var step = 0; step < 2 * CoordinatePasses; step++)
        {
            int samples;
            if (uFirst == (step % 2 == 0)) u = RefineMinimum(new SurfaceCurve(source, target, face, v, true), loU, hiU, SurfaceSteps, out samples);
            else v = RefineMinimum(new SurfaceCurve(source, target, face, u, false), loV, hiV, SurfaceSteps, out samples);
            measured += samples;
        }
        return new(u, v);
    }

    /// <summary>Measures the grid nodes of one block [i0, i1] × [j0, j1] that can matter to a search of this limit, halving the block until
    /// it is four cells across; a node left out keeps +∞. The solid's distance changes by at most the length moved, and a node of the block
    /// lies within the block's half extents of its centre, so a centre farther than the limit plus that length has every node beyond the
    /// limit. The limit is the margin plus half a cell each way. A minimum's descent keeps to the cells around it (<see cref="Descend"/>),
    /// where every point lies within half a cell each way of a node no nearer than the minimum; so a minimum beyond the limit stays
    /// beyond the margin wherever its descent ends. A neighbour left out is farther than any node within the limit, so it changes no
    /// minimum there. The search therefore refines the same minima within the limit, and finds the same contacts, as one that measures
    /// every node.</summary>
    private static void MeasureBlock(HollowSolid source, HollowSolid target, int face, Vector2 cell, float limit, Span<float> grid,
        int i0, int i1, int j0, int j1, ref int measured)
    {
        const int width = SurfacePartitions + 1, leaf = 4;
        var i = (i0 + i1) / 2; var j = (j0 + j1) / 2;
        var distance = MeasureNode(source, target, face, grid, i, j, ref measured);
        var reachU = .5f * (i1 - i0) * cell.X; var reachV = .5f * (j1 - j0) * cell.Y;
        if (distance - (reachU + reachV) > limit) return;
        if (i1 - i0 > leaf && (reachU >= reachV || j1 - j0 <= leaf))
        {
            MeasureBlock(source, target, face, cell, limit, grid, i0, i, j0, j1, ref measured);
            MeasureBlock(source, target, face, cell, limit, grid, i, i1, j0, j1, ref measured);
        }
        else if (j1 - j0 > leaf)
        {
            MeasureBlock(source, target, face, cell, limit, grid, i0, i1, j0, j, ref measured);
            MeasureBlock(source, target, face, cell, limit, grid, i0, i1, j, j1, ref measured);
        }
        else
        {
            for (var k = i0; k <= i1; k++)
                for (var l = j0; l <= j1; l++)
                    if (grid[k * width + l] == float.PositiveInfinity) MeasureNode(source, target, face, grid, k, l, ref measured);
        }
    }

    /// <summary>The halvings that may show a minimum's cells to lie beyond the margin before it is refined: 63 distances at most, against
    /// the few hundred of a refinement.</summary>
    private const int BracketHalvings = 5;

    /// <summary>Whether any point of a patch may lie within a limit of the target: false only when halving it shows every part beyond the
    /// limit, by the rule of <see cref="MeasureBlock"/>. The rates bound the distance's change per unit u and per unit v.</summary>
    private static bool MayReach(HollowSolid source, HollowSolid target, int face, Vector2 rates, float limit,
        float loU, float hiU, float loV, float hiV, int halvings, ref int measured)
    {
        var u = .5f * (loU + hiU); var v = .5f * (loV + hiV);
        measured++;
        var distance = target.Distance(source.SurfacePoint(face, u, v));
        var reachU = .5f * (hiU - loU) * rates.X; var reachV = .5f * (hiV - loV) * rates.Y;
        if (distance - (reachU + reachV) > limit) return false;
        if (halvings == 0 || distance <= limit) return true;
        return reachU >= reachV
            ? MayReach(source, target, face, rates, limit, loU, u, loV, hiV, halvings - 1, ref measured) ||
                MayReach(source, target, face, rates, limit, u, hiU, loV, hiV, halvings - 1, ref measured)
            : MayReach(source, target, face, rates, limit, loU, hiU, loV, v, halvings - 1, ref measured) ||
                MayReach(source, target, face, rates, limit, loU, hiU, v, hiV, halvings - 1, ref measured);
    }

    private static float MeasureNode(HollowSolid source, HollowSolid target, int face, Span<float> grid, int i, int j, ref int measured)
    {
        measured++;
        return grid[i * (SurfacePartitions + 1) + j] = target.Distance(source.SurfacePoint(face,
            (float)i / SurfacePartitions, (float)j / SurfacePartitions));
    }

    private static bool IsSurfaceMinimum(ReadOnlySpan<float> grid, int width, int i, int j)
    {
        var value = grid[i * width + j];
        var minimum = true;
        var strict = false;
        for (var di = -1; di <= 1; di++)
            for (var dj = -1; dj <= 1; dj++)
            {
                var ni = i + di; var nj = j + dj;
                if (ni < 0 || ni > SurfacePartitions || nj < 0 || nj > SurfacePartitions) continue;
                var neighbour = grid[ni * width + nj];
                minimum &= value <= neighbour;
                strict |= value < neighbour;
            }
        // Flat/coincident regions retain deterministic quarter-turn witnesses.
        return minimum && (strict || (i % 8 == 0 && j % 8 == 0));
    }

    /// <summary>The meridians a plane query samples around a hollow solid's axis, evenly spaced from its deepest support's azimuth.</summary>
    private const int PlaneMeridians = 16;

    /// <summary>A plane against a hollow solid: the support toward the plane near five references (the plane's origin and the solid's
    /// reach along ±X and ±Z), then the support in each of <see cref="PlaneMeridians"/> meridians spaced evenly from the deepest
    /// support's azimuth, every one measured by the plane and kept within the margin. A solid lying within the margin over more than
    /// one region (a ring lying nearly flat, a tube standing nearly on its end) keeps a point in each region it reaches, not its single
    /// extreme point; the merge and the four-point reduction bound the manifold (Physics Core §5.2 item 3).</summary>
    private static void CollidePlaneHollow(HollowPartner plane, HollowSolid hollow, float margin, ref CandidateBuffer points)
    {
        var normal = plane.U1;
        var deepest = Vector3.Zero;
        for (var k = 0; k < 5; k++)
        {
            var radial = k switch { 1 => hollow.X, 2 => hollow.Z, 3 => -hollow.X, 4 => -hollow.Z, _ => Vector3.Zero };
            var reference = k == 0 ? plane.Position : hollow.Position + hollow.Reach * radial;
            var witness = hollow.SupportNear(-normal, reference);
            if (k == 0) deepest = witness - hollow.Position;
            var gap = Vector3.Dot(witness - plane.Position, normal);
            AddHollowCandidate(ref points, 0, -normal, witness - .5f * gap * normal, gap,
                Feature(HollowFeature.Support, k), HollowContactSupport.Material, margin);
        }
        var start = MathF.Atan2(Vector3.Dot(deepest, hollow.Z), Vector3.Dot(deepest, hollow.X));
        for (var m = 1; m < PlaneMeridians; m++)
        {
            var angle = start + m * MathF.Tau / PlaneMeridians;
            var reference = hollow.Position + hollow.Reach * (MathF.Cos(angle) * hollow.X + MathF.Sin(angle) * hollow.Z);
            if (!hollow.MeridianSupport(-normal, angle, reference, out var witness)) continue;
            var gap = Vector3.Dot(witness - plane.Position, normal);
            AddHollowCandidate(ref points, 0, -normal, witness - .5f * gap * normal, gap,
                Feature(HollowFeature.Support, 4 + m), HollowContactSupport.Material, margin);
        }
    }
}
