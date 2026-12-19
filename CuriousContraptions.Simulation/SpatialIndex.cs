using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The capability whose exact tests a query's collider visits are counted under (ENGINE-SPATIAL-QUERIES D13).</summary>
internal enum QueryUser { Pairs, Guides, CompliantSurfaces, Airflow, Chambers }

/// <summary>Which of the two persistent trees holds a collider (D2), or neither while the collider is absent from the tick.</summary>
internal enum SpatialTree : byte { None, Static, Dynamic }

/// <summary>The admitted world's spatial index (Physics Core §5.1, ENGINE-SPATIAL-QUERIES D1–D5): a static and a dynamic
/// <see cref="QuadBvh"/> over collider slots, each collider's tight box T and velocity margin m, the body→collider ranges and the
/// jointed body pairs. The static tree holds the colliders of static bodies whose geometry is fixed (no extrusion binding, no gas-shape
/// row); the dynamic tree holds every other collider. Both trees hold disabled colliders too, because participation is a property each
/// user filters on (an airflow receiver on a disabled collider still receives flow); the pair definition excludes them.
/// <see cref="Decode"/> runs once per tick after the source tables are read; <see cref="Sync"/> refreshes every dynamic-tree collider's
/// pose, box and margin and reinserts a leaf whose margin box has left its fat box (F = T ± 2m on insertion), so a resting collider never
/// moves its node. The trees carry no state that a kept or discarded tick must restore: a stale fat box is checked at the next sync.</summary>
internal sealed class SpatialIndex(SolverDiagnostics diagnostics)
{
    /// <summary>The margin every collider carries whatever its motion: the narrowphase margin (D3).</summary>
    public const float Slop = WorkshopConstraintSolver.NarrowphaseMargin;
    /// <summary>The plane collider's tight box is its half-space within this distance of its point on each axis (D7).</summary>
    public const float PlaneHalfWidth = 100f;
    private static readonly Vector3 StaticReach = new(Slop);

    private readonly QuadBvh _staticTree = new();
    private readonly QuadBvh _dynamicTree = new();
    private SimCollider?[] _bySlot = [];
    private SpatialTree[] _tree = [];
    private SpatialTree[] _previousTree = [];
    private Vector3[] _min = [], _max = [];
    private Vector3[] _fatMin = [], _fatMax = [];
    private float[] _margin = [];
    private bool[] _movingStatic = [];
    private int[] _bodyStart = [], _bodyNext = [], _bodyColliders = [];
    private readonly List<int> _staticMembers = new(16);
    private readonly List<int> _dynamicMembers = new(32);
    private readonly HashSet<(int, int)> _jointed = [];
    private readonly List<int> _hits = new(32);
    private int _slots, _bodySlots;
    private bool _built;

    public SolverDiagnostics Diagnostics { get; } = diagnostics;

    /// <summary>The number of collider slots this tick.</summary>
    public int Slots => _slots;

    /// <summary>The collider at <paramref name="slot"/>, or null when it is absent from the tick.</summary>
    public SimCollider? Collider(int slot) => _bySlot[slot];

    /// <summary>The tree holding <paramref name="slot"/>.</summary>
    public SpatialTree TreeOf(int slot) => _tree[slot];

    /// <summary>Collider <paramref name="slot"/>'s tight box at the last sync or decode.</summary>
    public void Bounds(int slot, out Vector3 min, out Vector3 max) => (min, max) = (_min[slot], _max[slot]);

    /// <summary>Collider <paramref name="slot"/>'s margin m at the last sync or decode.</summary>
    public float Margin(int slot) => _margin[slot];

    /// <summary>The slots of body <paramref name="bodySlot"/>'s colliders, ascending.</summary>
    public ReadOnlySpan<int> BodyColliders(int bodySlot) =>
        (uint)bodySlot < (uint)_bodySlots
            ? _bodyColliders.AsSpan(_bodyStart[bodySlot], _bodyStart[bodySlot + 1] - _bodyStart[bodySlot])
            : [];

    /// <summary>Sizes the slot columns for <paramref name="slots"/> colliders and clears the moving-static marks.</summary>
    public void BeginDecode(int slots)
    {
        if (_bySlot.Length < slots)
        {
            var size = Math.Max(slots, 2 * _bySlot.Length);
            Array.Resize(ref _bySlot, size); Array.Resize(ref _tree, size); Array.Resize(ref _previousTree, size);
            Array.Resize(ref _min, size); Array.Resize(ref _max, size); Array.Resize(ref _fatMin, size); Array.Resize(ref _fatMax, size);
            Array.Resize(ref _margin, size); Array.Resize(ref _movingStatic, size);
        }
        _slots = slots;
        Array.Clear(_movingStatic, 0, slots);
    }

    /// <summary>Marks collider <paramref name="slot"/> as moving although its body is static (a gas-shape row changes its radius).
    /// Called between <see cref="BeginDecode"/> and <see cref="Decode"/>.</summary>
    public void MarkMovingStatic(int slot) => _movingStatic[slot] = true;

    /// <summary>The tick's decode (D2, D4): each collider's tree, the body→collider ranges and the jointed body pairs (a prismatic or
    /// revolute joint whose collision flag is clear). The static tree is rebuilt when its membership or any member's box changed; the
    /// dynamic tree when its membership changed. The first decode builds both.</summary>
    public void Decode(IReadOnlyList<SimCollider> colliders, int bodySlots, IReadOnlyList<SimJoint> prismatics,
        IReadOnlyList<SimRevoluteJoint> revolutes)
    {
        Array.Copy(_tree, _previousTree, _slots);
        Array.Clear(_bySlot, 0, _slots);
        Array.Clear(_tree, 0, _slots);
        foreach (var collider in colliders)
        {
            var slot = collider.Index;
            _bySlot[slot] = collider;
            _tree[slot] = collider.Body.Motion == RigidMotionKind.Static && collider.Extrusion is null && !_movingStatic[slot]
                ? SpatialTree.Static : SpatialTree.Dynamic;
        }
        var staticChanged = !_built;
        var dynamicChanged = !_built;
        for (var slot = 0; slot < _slots; slot++)
        {
            var tree = _tree[slot];
            var previous = _previousTree[slot];
            if (tree != previous)
            {
                staticChanged |= tree == SpatialTree.Static || previous == SpatialTree.Static;
                dynamicChanged |= tree == SpatialTree.Dynamic || previous == SpatialTree.Dynamic;
            }
            if (tree != SpatialTree.Static) continue;
            TightBounds(_bySlot[slot]!, out var min, out var max);
            staticChanged |= min != _min[slot] || max != _max[slot];
            (_min[slot], _max[slot], _margin[slot]) = (min, max, Slop);
        }
        if (staticChanged) RebuildStatic();
        if (dynamicChanged) RebuildDynamic();
        _built = true;
        DecodeBodies(colliders, bodySlots);
        DecodeJoints(prismatics, revolutes);
    }

    /// <summary>Refreshes every dynamic-tree collider's pose, tight box and margin, reinserting each leaf whose margin box T ± m has left
    /// its fat box (D4, D5). Each reinsertion is counted on the diagnostics read.</summary>
    public void Sync()
    {
        foreach (var slot in _dynamicMembers)
        {
            var collider = _bySlot[slot]!;
            WorkshopCollisionKernels.RefreshCollider(collider);
            TightBounds(collider, out var min, out var max);
            var margin = MotionMargin(collider);
            (_min[slot], _max[slot], _margin[slot]) = (min, max, margin);
            var reach = new Vector3(margin);
            if (Inside(min - reach, max + reach, _fatMin[slot], _fatMax[slot])) continue;
            _dynamicTree.Remove(slot);
            InsertDynamic(slot);
            Diagnostics.RecordReinsertion();
        }
    }

    /// <summary>The substep's candidate pairs (D3): every two colliders whose margin boxes T ± m overlap, on different bodies, at least
    /// one dynamic, both enabled and not a jointed body pair, each as (lower slot, higher slot), sorted by that pair. The trees only cull;
    /// the definition decides.</summary>
    public void Pairs(List<(SimCollider ColA, SimCollider ColB)> pairs)
    {
        pairs.Clear();
        var visits = 0;
        foreach (var slot in _dynamicMembers)
        {
            var a = _bySlot[slot]!;
            if (a.Participation == CollisionParticipation.Disabled) continue;
            var reach = new Vector3(_margin[slot]);
            var (min, max) = (_min[slot] - reach, _max[slot] + reach);
            _hits.Clear();
            _dynamicTree.Query(min, max, _hits);
            // Static leaves hold their tight boxes and every static margin is the slop, so the static cull grows by it.
            _staticTree.Query(min - StaticReach, max + StaticReach, _hits);
            foreach (var other in _hits)
            {
                visits++;
                // A dynamic-tree pair is found from both sides; the lower slot keeps it.
                if (_tree[other] == SpatialTree.Dynamic && other <= slot) continue;
                var b = _bySlot[other]!;
                if (b.Participation == CollisionParticipation.Disabled || b.BodySlot == a.BodySlot) continue;
                if (a.Body.Motion == RigidMotionKind.Static && b.Body.Motion == RigidMotionKind.Static) continue;
                var otherReach = new Vector3(_margin[other]);
                if (!Overlap(min, max, _min[other] - otherReach, _max[other] + otherReach)) continue;
                if (_jointed.Contains(BodyPair(a.BodySlot, b.BodySlot))) continue;
                pairs.Add(slot < other ? (a, b) : (b, a));
            }
        }
        pairs.Sort(PairOrder.Instance);
        Diagnostics.RecordVisits(QueryUser.Pairs, visits);
    }

    /// <summary>Appends to <paramref name="hits"/> the slot of every collider (enabled or not) whose tight box overlaps the closed box
    /// <paramref name="min"/> to <paramref name="max"/>, ascending; each tree candidate tested is a visit of <paramref name="user"/>.</summary>
    public void Overlapping(Vector3 min, Vector3 max, List<int> hits, QueryUser user)
    {
        var first = hits.Count;
        _hits.Clear();
        _staticTree.Query(min, max, _hits);
        _dynamicTree.Query(min, max, _hits);
        foreach (var slot in _hits)
            if (Overlap(min, max, _min[slot], _max[slot])) hits.Add(slot);
        hits.Sort(first, hits.Count - first, null);
        Diagnostics.RecordVisits(user, _hits.Count);
    }

    /// <summary>A collider's tight box (D7 for a plane): the box of its material at its current pose.</summary>
    public static void TightBounds(SimCollider c, out Vector3 min, out Vector3 max)
    {
        var centre = c.Position;
        switch (c.Shape)
        {
            case ShapeKind.Sphere:
                (min, max) = (centre - new Vector3(c.Radius), centre + new Vector3(c.Radius));
                return;
            case ShapeKind.Box:
                var box = new Vector3(
                    c.Hx * MathF.Abs(c.U0.X) + c.Hy * MathF.Abs(c.U1.X) + c.Hz * MathF.Abs(c.U2.X),
                    c.Hx * MathF.Abs(c.U0.Y) + c.Hy * MathF.Abs(c.U1.Y) + c.Hz * MathF.Abs(c.U2.Y),
                    c.Hx * MathF.Abs(c.U0.Z) + c.Hy * MathF.Abs(c.U1.Z) + c.Hz * MathF.Abs(c.U2.Z));
                (min, max) = (centre - box, centre + box);
                return;
            case ShapeKind.Cylinder:
                var cylinder = new Vector3(WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitX),
                    WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitY),
                    WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitZ));
                (min, max) = (centre - cylinder, centre + cylinder);
                return;
            case ShapeKind.Plane:
                PlaneBounds(centre, c.U1, out min, out max);
                return;
            case ShapeKind.Tube or ShapeKind.Torus or ShapeKind.Frustum:
                WorkshopCollisionKernels.Hollow(c).Bounds(out min, out max);
                return;
            default:
                throw new ArgumentException("A spatial bound requires an admitted collider shape.", nameof(c));
        }
    }

    /// <summary>The box of the cube <paramref name="point"/> ± <see cref="PlaneHalfWidth"/> intersected with the half-space
    /// n·(x − p) ≤ 0, per axis in closed form (D7): along axis k, the extreme coordinate reachable with every other axis at the cube face
    /// that lowers n·(x − p) most.</summary>
    public static void PlaneBounds(Vector3 point, Vector3 normal, out Vector3 min, out Vector3 max)
    {
        const float w = PlaneHalfWidth;
        var total = MathF.Abs(normal.X) + MathF.Abs(normal.Y) + MathF.Abs(normal.Z);
        var (lowX, highX) = PlaneAxis(normal.X, total);
        var (lowY, highY) = PlaneAxis(normal.Y, total);
        var (lowZ, highZ) = PlaneAxis(normal.Z, total);
        min = point + new Vector3(lowX, lowY, lowZ);
        max = point + new Vector3(highX, highY, highZ);

        static (float Low, float High) PlaneAxis(float n, float total)
        {
            var bound = w * (total - MathF.Abs(n));
            return n > 0f ? (-w, MathF.Min(w, bound / n)) : n < 0f ? (MathF.Max(-w, bound / n), w) : (-w, w);
        }
    }

    /// <summary>A collider's margin m (D3): |v|h + |ω|·reach·h + <see cref="Slop"/> on a dynamic body, <see cref="Slop"/> on a static one.</summary>
    public static float MotionMargin(SimCollider c)
    {
        var body = c.Body;
        if (body.Motion != RigidMotionKind.Dynamic) return Slop;
        const float h = WorkshopConstraintSolver.SubstepSeconds;
        return body.LinearVelocity.Length() * h + body.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(c) * h + Slop;
    }

    public static bool Overlap(Vector3 minA, Vector3 maxA, Vector3 minB, Vector3 maxB) =>
        minA.X <= maxB.X && maxA.X >= minB.X && minA.Y <= maxB.Y && maxA.Y >= minB.Y && minA.Z <= maxB.Z && maxA.Z >= minB.Z;

    private static bool Inside(Vector3 min, Vector3 max, Vector3 outerMin, Vector3 outerMax) =>
        min.X >= outerMin.X && min.Y >= outerMin.Y && min.Z >= outerMin.Z && max.X <= outerMax.X && max.Y <= outerMax.Y && max.Z <= outerMax.Z;

    private static (int, int) BodyPair(int a, int b) => a < b ? (a, b) : (b, a);

    private void RebuildStatic()
    {
        _staticMembers.Clear();
        for (var slot = 0; slot < _slots; slot++) if (_tree[slot] == SpatialTree.Static) _staticMembers.Add(slot);
        _staticTree.Build(CollectionsMarshal.AsSpan(_staticMembers), _min, _max, _slots);
    }

    private void RebuildDynamic()
    {
        _dynamicMembers.Clear();
        for (var slot = 0; slot < _slots; slot++)
        {
            if (_tree[slot] != SpatialTree.Dynamic) continue;
            _dynamicMembers.Add(slot);
            TightBounds(_bySlot[slot]!, out _min[slot], out _max[slot]);
            _margin[slot] = MotionMargin(_bySlot[slot]!);
            var fat = new Vector3(2f * _margin[slot]);
            (_fatMin[slot], _fatMax[slot]) = (_min[slot] - fat, _max[slot] + fat);
        }
        _dynamicTree.Build(CollectionsMarshal.AsSpan(_dynamicMembers), _fatMin, _fatMax, _slots);
    }

    private void InsertDynamic(int slot)
    {
        var fat = new Vector3(2f * _margin[slot]);
        (_fatMin[slot], _fatMax[slot]) = (_min[slot] - fat, _max[slot] + fat);
        _dynamicTree.Insert(slot, _fatMin[slot], _fatMax[slot]);
    }

    private void DecodeBodies(IReadOnlyList<SimCollider> colliders, int bodySlots)
    {
        _bodySlots = bodySlots;
        if (_bodyStart.Length < bodySlots + 1)
        {
            _bodyStart = new int[bodySlots + 1];
            _bodyNext = new int[bodySlots];
        }
        if (_bodyColliders.Length < colliders.Count) _bodyColliders = new int[Math.Max(colliders.Count, 2 * _bodyColliders.Length)];
        Array.Clear(_bodyStart, 0, bodySlots + 1);
        foreach (var collider in colliders) _bodyStart[collider.BodySlot + 1]++;
        for (var body = 0; body < bodySlots; body++) _bodyStart[body + 1] += _bodyStart[body];
        Array.Copy(_bodyStart, _bodyNext, bodySlots);
        for (var slot = 0; slot < _slots; slot++)
            if (_bySlot[slot] is { } collider) _bodyColliders[_bodyNext[collider.BodySlot]++] = slot;
    }

    private void DecodeJoints(IReadOnlyList<SimJoint> prismatics, IReadOnlyList<SimRevoluteJoint> revolutes)
    {
        _jointed.Clear();
        foreach (var joint in prismatics) if (joint.Collision == 0) _jointed.Add(BodyPair(joint.A.BodySlot, joint.B.BodySlot));
        foreach (var joint in revolutes) if (joint.Collision == 0) _jointed.Add(BodyPair(joint.A.BodySlot, joint.B.BodySlot));
    }

    private sealed class PairOrder : IComparer<(SimCollider ColA, SimCollider ColB)>
    {
        public static readonly PairOrder Instance = new();

        public int Compare((SimCollider ColA, SimCollider ColB) x, (SimCollider ColA, SimCollider ColB) y)
        {
            var first = x.ColA.Index.CompareTo(y.ColA.Index);
            return first != 0 ? first : x.ColB.Index.CompareTo(y.ColB.Index);
        }
    }
}
