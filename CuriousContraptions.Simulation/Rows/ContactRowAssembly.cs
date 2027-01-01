using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One latched <c>ContactWork</c> release L1 offers on a contact between its owner and a target (Multi-Domain §1, contact
/// work): its work's source handle, its store's payer handle (the store handle) and its <c>TargetSpeed</c> (m/s).</summary>
internal readonly record struct ContactWorkRelease(ulong Work, int StorePayer, float TargetSpeed);

/// <summary>One <c>ContactWork</c> release row of a substep's contact assembly: its table row, its work's source handle and the sorted
/// point it was first released on. It covers every sorted point that joins that point's two bodies.</summary>
internal readonly record struct ContactReleaseRow(int Row, ulong Work, int Point);

/// <summary>L1's <c>ContactWork</c> table as L4 reads it (Multi-Domain §1, contact work): for one contact point and its normal row's
/// approach speed at substep start, before the substep's loads (m/s), whether a latched work releases on its owner and target this
/// substep, the next such work in slot order on each call. The reader applies the owner and target match, the admission speed, the
/// pair's cooldown and at most one release per work and target per tick, so each work on an owner releases independently.</summary>
internal interface IContactWorkReleases
{
    bool TryRelease(ContactPoint point, float approach, out ContactWorkRelease release);
}

/// <summary>The canonical pair order of contact points (Physics Core §5.3): by collider pair, then by feature, then (a tie only two
/// points of one feature can reach) by position and normal.</summary>
internal readonly struct ContactPointOrder : IComparer<ContactPoint>
{
    public int Compare(ContactPoint? a, ContactPoint? b)
    {
        var c = ContactRowAssembly.PairOf(a!).CompareTo(ContactRowAssembly.PairOf(b!));
        if (c == 0) c = a!.Feature.CompareTo(b!.Feature);
        if (c == 0) c = Compare(a!.Point, b!.Point);
        return c != 0 ? c : Compare(a!.Normal, b!.Normal);
    }

    private static int Compare(Vector3 a, Vector3 b)
    {
        var c = a.X.CompareTo(b.X);
        if (c == 0) c = a.Y.CompareTo(b.Y);
        return c != 0 ? c : a.Z.CompareTo(b.Z);
    }
}

/// <summary>L4 for the contact families (Physics Core §5.3, §5.5, §5.6). L3's contact points, in whatever order L3 produced them, are
/// first sorted into the canonical pair order: by collider pair (min(A, B), max(A, B)) over collider handles, then by the point's
/// <c>FeatureId</c>, then (a tie only two points of one feature can reach) by the point's position and normal, so the rows' order and
/// keys are independent of traversal order. Each collider pair then gives:
/// - one normal row per point, `Speculative` with target −s/h while s = gap + s_slop &gt; 0, otherwise `Soft(60 Hz, ζ = 10)` with
///   the capped Push bias and target 0 after Push, unilateral {0, +∞};
/// - one central friction patch per group of co-planar points (§5.6 item 1: every member's normal compatible with every other's, and
///   the same driven surfaces on each side), its two tangent rows and its twist row r·ω_rel about the patch's unweighted centroid and
///   RMS tangent radius r, one `Coulomb` block bounded by μ times its members' normal impulses; a `DrivenSurface` side adds its
///   coordinate's source bodies to the tangent rows (reciprocal), so the surface's tangent velocity is the coupled row's target 0;
/// - one rolling block per patch that rolls on at least one side (§5.6 item 2: today's rolling geometry, its radius the larger of the
///   sides'), bounded by C_rr·r times the same normal impulses: one row about a line support's axis, two about a point support's
///   tangents.
/// - for each release L1's <c>ContactWork</c> table makes, taking the points in the canonical pair order (each work on the first point
///   it releases on, at most once per work and target), one release row for the point's two bodies, its owner and its target, whatever
///   their colliders (Multi-Domain §1, contact work): `BudgetResolved`, target <c>TargetSpeed</c> in the Kick pass only, bound
///   [0, λ_cap] by its store's kick split, listing every normal row between the two bodies, each of which it covers; its Jacobian until
///   the Kick pass's admission is the first point's normal. Every patch holding a covered point names each release covering it once
///   among its normal rows, with the weight the admission sets to that patch's share of the kick (§5.6 item 1). A <c>TargetSpeed</c>
///   below the floor (2⁻⁶ m/s) adds no row.
/// A patch with μ = 0 has no friction rows and a patch with C_rr = 0 no rolling rows. Warm application and the friction warm key's
/// normal matching (§5.6 item 3), the PostBounce bounce targets and the Kick pass's rows are the passes' (S, L7), not L4's.</summary>
internal sealed class ContactRowAssembly
{
    /// <summary>The contact normal rows' Soft class (Physics Core §5.5 values): 60 Hz, ζ = 10.</summary>
    public const float NormalFrequency = 60f, NormalDampingRatio = 10f;
    /// <summary>s_slop (Physics Core §5.5, Speculative): 0.2 mm.</summary>
    public const float SpeculativeSlop = PhysicalTolerance.ContactSeparationMetres;
    /// <summary>The touching tolerance of a patch's support set, δ_rest (Physics Core §7 Resting Penetration, §5.6): a point whose
    /// separation at the substep's start is at most this is touching.</summary>
    public const float TouchingSeparation = 1f / 512f;

    private const RowPasses NormalPasses = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;
    private const RowPasses SweepPasses = RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;

    private readonly List<ContactPoint> _points = new(64);
    private ContactPoint[] _pointSpare = [];
    private readonly List<ContactPoint> _supporting = new(64);
    private int[] _normalRow = [], _patchOf = [], _indexInPair = [];
    private readonly List<ContactReleaseRow> _releases = new(8);
    private SimDrivenSurface?[] _surfaceA = [], _surfaceB = [];
    private Vector3[] _projected = new Vector3[64];
    private readonly List<int> _patchRows = new(64);
    private readonly List<int> _patchSupport = new(64);

    /// <summary>The points of the last <see cref="Assemble"/>, in the canonical pair order.</summary>
    public IReadOnlyList<ContactPoint> SortedPoints => _points;

    /// <summary>Each sorted point's normal row in the last assembly's table.</summary>
    public ReadOnlySpan<int> NormalRows => _normalRow.AsSpan(0, _points.Count);

    /// <summary>The last assembly's <c>ContactWork</c> release rows, in the order they were made.</summary>
    public IReadOnlyList<ContactReleaseRow> Releases => _releases;

    /// <summary>The canonical handle of a point's collider pair (Physics Core §5.3).</summary>
    public static ulong PairOf(ContactPoint point) => CanonicalRowOrder.Pair((uint)point.ColA.Index, (uint)point.ColB.Index);

    /// <summary>Writes every contact row of <paramref name="points"/> into <paramref name="table"/>. <paramref name="nextBlock"/> is
    /// the table's next unused <c>Coulomb</c> block id, advanced past every block written. <paramref name="releases"/>, L1's
    /// <c>ContactWork</c> table, adds each latched release's row; none without it. The normal rows come first, then the release rows
    /// (a release lists normal rows of collider pairs on either side of its own), then the patches (which name the releases).</summary>
    public void Assemble(RowTable table, IReadOnlyList<ContactPoint> points, IReadOnlyList<SimDrivenSurface> surfaces, float step,
        ref int nextBlock, IContactWorkReleases? releases = null)
    {
        _points.Clear();
        _releases.Clear();
        AddRows(table, points, 0, surfaces, step, ref nextBlock, releases);
    }

    /// <summary>Adds the rows of the points of a returned island (Physics Core §5.3, life of an island), <paramref name="points"/> from
    /// <paramref name="first"/> on, to the last assembly's. No earlier point is on a collider pair of theirs: both colliders' bodies are
    /// static or were stored in the island, and such a pair is not searched. None of them releases a <c>ContactWork</c>. An island for
    /// which either did not hold had not been stored.</summary>
    public void Append(RowTable table, IReadOnlyList<ContactPoint> points, int first, IReadOnlyList<SimDrivenSurface> surfaces, float step,
        ref int nextBlock) => AddRows(table, points, first, surfaces, step, ref nextBlock, null);

    private void AddRows(RowTable table, IReadOnlyList<ContactPoint> points, int first, IReadOnlyList<SimDrivenSurface> surfaces, float step,
        ref int nextBlock, IContactWorkReleases? releases)
    {
        var from = _points.Count;
        for (var i = first; i < points.Count; i++) _points.Add(points[i]);
        Ordering.Sort(CollectionsMarshal.AsSpan(_points)[from..], ref _pointSpare, default(ContactPointOrder));
        var n = _points.Count;
        Grow(ref _normalRow, n); Grow(ref _patchOf, n); Grow(ref _indexInPair, n);
        Grow(ref _surfaceA, n); Grow(ref _surfaceB, n);
        for (var start = from; start < n;)
        {
            var pair = PairOf(_points[start]);
            var end = start + 1;
            while (end < n && PairOf(_points[end]) == pair) end++;
            for (var i = start; i < end; i++)
            {
                _indexInPair[i] = i - start;
                _normalRow[i] = NormalRow(table, _points[i], pair, i - start, step);
            }
            start = end;
        }
        if (releases is not null) AssembleReleases(table, releases);
        for (var start = from; start < n;)
        {
            var pair = PairOf(_points[start]);
            var end = start + 1;
            while (end < n && PairOf(_points[end]) == pair) end++;
            AssemblePatches(table, surfaces, pair, start, end, ref nextBlock);
            start = end;
        }
    }

    /// <summary>The release rows (Multi-Domain §1, contact work): each point in the canonical pair order is offered to L1's table until
    /// no further work releases on it; each release at or above the TargetSpeed floor adds one row for the point's two bodies and covers
    /// every point between them, listing each one's normal row (weight 0 until the Kick pass's admission). The table releases each work
    /// at most once per target, so works sharing an owner and target each add their own row.</summary>
    private void AssembleReleases(RowTable table, IContactWorkReleases releases)
    {
        for (var i = 0; i < _points.Count; i++)
        {
            while (releases.TryRelease(_points[i], table.Approach[_normalRow[i]], out var release))
            {
                if (release.TargetSpeed < FiniteWorkAdmission.TargetSpeedFloor) continue;
                var point = _points[i];
                var r = ReleaseRow(table, point, PairOf(point), _indexInPair[i], release);
                for (var j = 0; j < _points.Count; j++)
                    if (SameBodies(_points[j], point)) table.AddNormalRow(_normalRow[j], 0f);
                _releases.Add(new(r, release.Work, i));
            }
        }
    }

    /// <summary>Whether two points join the same two bodies, in either order.</summary>
    internal static bool SameBodies(ContactPoint a, ContactPoint b) =>
        (a.A == b.A && a.B == b.B) || (a.A == b.B && a.B == b.A);

    private void AssemblePatches(RowTable table, IReadOnlyList<SimDrivenSurface> surfaces, ulong pair, int start, int end, ref int nextBlock)
    {
        var patches = FormPatches(surfaces, start, end);
        var first = _points[start];
        var friction = MathF.Sqrt(first.ColA.Friction * first.ColB.Friction);
        var rolling = MathF.Max(first.ColA.RollingResistance, first.ColB.RollingResistance);
        for (var patch = 0; patch < patches; patch++)
        {
            _patchRows.Clear();
            for (var i = start; i < end; i++) if (_patchOf[i] == patch) _patchRows.Add(i);
            var normal = PatchSupport();
            if (friction > 0f) FrictionPatch(table, pair, patch, friction, normal, ref nextBlock);
            if (rolling > 0f) RollingBlock(table, pair, patch, rolling, normal, ref nextBlock);
        }
    }

    private static int NormalRow(RowTable table, ContactPoint point, ulong pair, int index, float step)
    {
        var s = point.Gap + SpeculativeSlop;
        var speculative = s > 0f;
        var r = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, pair, index, (uint)point.Feature),
            new(RowSourceTable.ContactPairs, 0, pair, index, (uint)point.Feature),
            speculative ? RowSoftness.Speculative : RowSoftness.Soft, RowBoundKind.Fixed, NormalPasses);
        var normal = point.Normal;
        BodyEntries.Add(table, point.A, normal, Vector3.Cross(point.Point - point.A.CentreOfMass, normal));
        BodyEntries.Add(table, point.B, -normal, -Vector3.Cross(point.Point - point.B.CentreOfMass, normal));
        table.Error[r] = point.Gap;
        table.Lower[r] = 0f;
        table.Restitution[r] = WorkshopConstraintSolver.PairRestitution(point.ColA, point.ColB);
        table.BounceThreshold[r] = WorkshopConstraintSolver.PairBounceThreshold(point.ColA, point.ColB);
        table.Approach[r] = -(BodyEntries.StartVelocity(point.A, normal, Vector3.Cross(point.Point - point.A.CentreOfMass, normal)) +
            BodyEntries.StartVelocity(point.B, -normal, -Vector3.Cross(point.Point - point.B.CentreOfMass, normal)));
        if (speculative)
        {
            var target = -s / step;
            table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
        }
        else
        {
            table.Stiffness[r] = NormalFrequency; table.Damping[r] = NormalDampingRatio; table.PushCap[r] = RowAssembly.PushSpeed;
            table.TargetPush[r] = RowAssembly.PushTarget(s, NormalFrequency, NormalDampingRatio, step, 0f);
        }
        return r;
    }

    /// <summary>A <c>ContactWork</c> release row for the two bodies of <paramref name="point"/>, the point it was first released on
    /// (Multi-Domain §1, contact work): that point's normal entries until the Kick pass's admission replaces them, Kick pass only, target
    /// <c>TargetSpeed</c>, side <c>Release</c>, its store's payer, keyed by its work and that point.</summary>
    private static int ReleaseRow(RowTable table, ContactPoint point, ulong pair, int index, ContactWorkRelease release)
    {
        var r = table.Add(new(RowFamily.ContactWorkRelease, RowSourceTable.ContactWorks, release.Work, pair, index, (uint)point.Feature),
            new(RowSourceTable.ContactWorks, release.Work, pair, index, (uint)point.Feature), RowSoftness.Rigid,
            RowBoundKind.BudgetResolved, RowPasses.Kick);
        var normal = point.Normal;
        BodyEntries.Add(table, point.A, normal, Vector3.Cross(point.Point - point.A.CentreOfMass, normal));
        BodyEntries.Add(table, point.B, -normal, -Vector3.Cross(point.Point - point.B.CentreOfMass, normal));
        table.TargetKick[r] = release.TargetSpeed;
        table.Side[r] = BudgetSide.Release;
        table.StorePayer[r] = release.StorePayer;
        return r;
    }

    /// <summary>Groups the pair's points into patches in canonical order: a point joins the first patch whose surfaces match its own and
    /// whose every member's normal is compatible with its own (§5.6 item 1), else opens the next. Returns the patch count; patches are
    /// numbered in the order of their lowest member's place, so by their lowest member contact's <c>FeatureId</c>.</summary>
    private int FormPatches(IReadOnlyList<SimDrivenSurface> surfaces, int start, int end)
    {
        var patches = 0;
        for (var i = start; i < end; i++)
        {
            var point = _points[i];
            SimDrivenSurface? surfaceA = null, surfaceB = null;
            for (var s = 0; s < surfaces.Count; s++)
            {
                if (surfaces[s].Owns(point.ColA, point.FaceA)) surfaceA = surfaces[s];
                if (surfaces[s].Owns(point.ColB, point.FaceB)) surfaceB = surfaces[s];
            }
            _surfaceA[i] = surfaceA; _surfaceB[i] = surfaceB;
            var match = -1;
            for (var patch = 0; patch < patches && match < 0; patch++)
            {
                var compatible = true;
                for (var j = start; j < i && compatible; j++)
                {
                    if (_patchOf[j] != patch) continue;
                    compatible = _surfaceA[j] == surfaceA && _surfaceB[j] == surfaceB &&
                        PhysicalTolerance.CompatibleContactNormals(point.Normal, _points[j].Normal,
                            Vector3.Distance(point.Point, _points[j].Point), SpeculativeSlop);
                }
                if (compatible) match = patch;
            }
            _patchOf[i] = match >= 0 ? match : patches++;
        }
        return patches;
    }

    /// <summary>Fills the patch's support set (Physics Core §5.6), the points that carry load: its touching points, or its deepest point
    /// when none touches. Returns the set's mean normal, the patch normal. A speculative point keeps its own normal row, catching an
    /// approach, but neither the friction patch nor the rolling footprint reads it.</summary>
    private Vector3 PatchSupport()
    {
        _patchSupport.Clear();
        var deepest = _patchRows[0];
        foreach (var i in _patchRows)
        {
            if (_points[i].Gap <= TouchingSeparation) _patchSupport.Add(i);
            if (_points[i].Gap < _points[deepest].Gap) deepest = i;
        }
        if (_patchSupport.Count == 0) _patchSupport.Add(deepest);
        var mean = Vector3.Zero;
        foreach (var i in _patchSupport) mean += _points[i].Normal;
        return Vector3.Normalize(mean);
    }

    private void FrictionPatch(RowTable table, ulong pair, int patch, float friction, Vector3 normal, ref int nextBlock)
    {
        var first = _points[_patchRows[0]];
        var count = _patchSupport.Count;
        var centroidA = Vector3.Zero; var centroidB = Vector3.Zero;
        foreach (var i in _patchSupport)
        {
            var point = _points[i];
            centroidA += point.Point - point.A.CentreOfMass;
            centroidB += point.Point - point.B.CentreOfMass;
        }
        centroidA /= count; centroidB /= count;
        var useA = BodyEntries.IsDynamic(first.A);
        var squared = 0f;
        foreach (var i in _patchSupport)
        {
            var point = _points[i];
            var offset = useA ? point.Point - point.A.CentreOfMass - centroidA : point.Point - point.B.CentreOfMass - centroidB;
            offset -= Vector3.Dot(offset, normal) * normal;
            squared += offset.LengthSquared();
        }
        var radius = MathF.Sqrt(squared / count);
        var axis = Vector3.Abs(normal);
        var least = axis.X <= axis.Y && axis.X <= axis.Z ? Vector3.UnitX : axis.Y <= axis.Z ? Vector3.UnitY : Vector3.UnitZ;
        var t1 = Vector3.Normalize(Vector3.Cross(normal, least));
        var t2 = Vector3.Cross(normal, t1);
        var block = nextBlock++;
        var surfaceA = _surfaceA[_patchRows[0]]; var surfaceB = _surfaceB[_patchRows[0]];
        for (var k = 0; k < 3; k++)
        {
            if (k == 2 && !(radius > 0f)) break;
            var tangent = k == 0 ? t1 : t2;
            CoulombRow(table, RowFamily.FrictionPatch, pair, patch, k, friction, block, normal, k < 2 ? tangent : normal);
            if (k < 2)
            {
                BodyEntries.Add(table, first.A, tangent, Vector3.Cross(centroidA, tangent));
                BodyEntries.Add(table, first.B, -tangent, -Vector3.Cross(centroidB, tangent));
                SurfaceEntries(table, surfaceA, tangent, 1f);
                SurfaceEntries(table, surfaceB, tangent, -1f);
            }
            else
            {
                BodyEntries.Add(table, first.A, Vector3.Zero, radius * normal);
                BodyEntries.Add(table, first.B, Vector3.Zero, -radius * normal);
            }
        }
    }

    /// <summary>A driven surface's reciprocal terms on its coordinate's source bodies: the surface's travel per radian along the
    /// tangent's share of its declared direction, about the source hinge's axis (today's coupled patch, <c>FrictionJacobian</c>).</summary>
    private static void SurfaceEntries(RowTable table, SimDrivenSurface? surface, Vector3 tangent, float sign)
    {
        if (surface is null) return;
        var source = surface.Source;
        var axis = Vector3.Transform(Vector3.UnitZ, source.A.Rotation * source.Qa);
        var direction = Vector3.Transform(surface.LocalDirection, surface.Collider.Body.Rotation);
        var angular = sign * surface.TravelPerRadian * Vector3.Dot(tangent, direction) * axis;
        BodyEntries.Add(table, source.A, Vector3.Zero, -angular);
        BodyEntries.Add(table, source.B, Vector3.Zero, angular);
    }

    private void RollingBlock(RowTable table, ulong pair, int patch, float rolling, Vector3 patchNormal, ref int nextBlock)
    {
        var surface = default(WorkshopConstraintSolver.RollingSurface);
        var coefficient = 0f;
        foreach (var i in _patchRows)
        {
            var point = _points[i];
            var local = WorkshopConstraintSolver.CombineRolling(WorkshopConstraintSolver.RollingGeometry(point, point.ColA, true),
                WorkshopConstraintSolver.RollingGeometry(point, point.ColB, false));
            surface = WorkshopConstraintSolver.CombineRolling(surface, local);
            coefficient = MathF.Max(coefficient, rolling * local.Arm);
        }
        if (!(coefficient > 0f)) return;
        _supporting.Clear();
        foreach (var i in _patchSupport) _supporting.Add(_points[i]);
        if (_projected.Length < _supporting.Count) _projected = new Vector3[Math.Max(_supporting.Count, 2 * _projected.Length)];
        // The rolling geometry decides whether the manifold rolls (Physics Core §5.6 item 2); the support set's footprint only refines its
        // axis when it is a line, and an area (a ring lying flat on its rolling surface) keeps the geometry's rows.
        var footprint = WorkshopConstraintSolver.SupportFootprint(_supporting, patchNormal, _projected.AsSpan(0, _supporting.Count));
        if (footprint.Support == WorkshopConstraintSolver.RollingSupport.Line && surface.Support != WorkshopConstraintSolver.RollingSupport.Flat)
            surface = surface.Support == WorkshopConstraintSolver.RollingSupport.Line &&
                MathF.Abs(Vector3.Dot(surface.Axis, footprint.Axis)) < WorkshopCollisionKernels.LineAlignment
                ? default : new(surface.Arm, footprint.Axis, WorkshopConstraintSolver.RollingSupport.Line);
        if (surface.Support == WorkshopConstraintSolver.RollingSupport.Flat) return;
        var first = _points[_patchRows[0]];
        var block = nextBlock++;
        if (surface.Support == WorkshopConstraintSolver.RollingSupport.Line)
        {
            var roll = Vector3.Normalize(surface.Axis - Vector3.Dot(surface.Axis, patchNormal) * patchNormal);
            RollingRow(table, first, pair, patch, 0, roll, coefficient, block, patchNormal);
            return;
        }
        var least = Vector3.Abs(patchNormal);
        var axis = least.X <= least.Y && least.X <= least.Z ? Vector3.UnitX : least.Y <= least.Z ? Vector3.UnitY : Vector3.UnitZ;
        var t1 = Vector3.Normalize(Vector3.Cross(patchNormal, axis));
        RollingRow(table, first, pair, patch, 0, t1, coefficient, block, patchNormal);
        RollingRow(table, first, pair, patch, 1, Vector3.Cross(patchNormal, t1), coefficient, block, patchNormal);
    }

    private void RollingRow(RowTable table, ContactPoint first, ulong pair, int patch, int index, Vector3 axis, float coefficient,
        int block, Vector3 patchNormal)
    {
        CoulombRow(table, RowFamily.RollingRow, pair, patch, index, coefficient, block, patchNormal, axis);
        BodyEntries.Add(table, first.A, Vector3.Zero, axis);
        BodyEntries.Add(table, first.B, Vector3.Zero, -axis);
    }

    /// <summary>A <c>Coulomb</c> row. Its order key holds its patch index; its warm key does not: a friction patch or rolling row is
    /// warm-started by its collider pair and a previous patch whose normal agrees with <paramref name="patchNormal"/> (§5.6 item 3), so
    /// a change of clipped feature membership, which can renumber the pair's patches, does not break the key. Its
    /// <paramref name="direction"/> carries the remembered impulse over from one substep's rows to the next one's.</summary>
    private void CoulombRow(RowTable table, RowFamily family, ulong pair, int patch, int index, float coefficient, int block,
        Vector3 patchNormal, Vector3 direction)
    {
        var r = table.Add(new(family, RowSourceTable.ContactPairs, 0, pair, index, (uint)patch),
            new(RowSourceTable.ContactPairs, 0, pair, index + (family == RowFamily.RollingRow ? 3 : 0), 0),
            RowSoftness.Rigid, RowBoundKind.Coulomb, SweepPasses);
        table.Coefficient[r] = coefficient;
        table.CoulombBlock[r] = block;
        table.PatchNormal[r] = patchNormal;
        table.Direction[r] = direction;
        // A patch's points join the same two bodies, so a release covering one covers all of them; each is named once, with the
        // weight the Kick pass's admission sets to this patch's share of the kick.
        foreach (var i in _patchRows) table.AddNormalRow(_normalRow[i], 1f);
        foreach (var release in _releases)
            if (SameBodies(_points[release.Point], _points[_patchRows[0]])) table.AddNormalRow(release.Row, 0f);
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
}
