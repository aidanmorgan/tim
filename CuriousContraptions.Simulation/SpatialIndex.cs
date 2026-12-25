using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The capability whose exact tests a query's collider visits are counted under (ENGINE-SPATIAL-QUERIES D13).</summary>
internal enum QueryUser { Pairs, Guides, CompliantSurfaces, Airflow, Chambers, Residence, Passage }

/// <summary>Which of the two persistent trees holds a collider (D2), or neither while the collider is absent from the tick.</summary>
internal enum SpatialTree : byte { None, Static, Dynamic }

/// <summary>The admitted world's spatial index (Physics Core §5.1, ENGINE-SPATIAL-QUERIES D1–D5): a static and a dynamic
/// <see cref="QuadBvh"/> over collider slots, each collider's tight box T and velocity margin m, the body→collider ranges and the
/// jointed body pairs. The static tree holds the colliders of static bodies whose geometry is fixed (no extrusion binding, no gas-shape
/// row); the dynamic tree holds every other collider. Both trees hold disabled colliders too, because participation is a property each
/// user filters on (an airflow receiver on a disabled collider still receives flow); the pair definition excludes them. A collider whose
/// box or margin is not finite is kept out of its tree until it is finite again, so it can poison no ancestor box and hide no other
/// collider; it then has no pairs and no query finds it (the integration already restores a non-finite pose, so this is a guard).
/// <see cref="Decode"/> runs once per tick after the source tables are read; <see cref="Sync"/> refreshes every dynamic-tree collider's
/// pose, box and margin and reinserts a leaf whose margin box has left its fat box (F = T ± 2m on insertion), so a resting collider never
/// moves its node, and in the same pass takes the origin reach R and the largest declared sample reach (D10). The trees and the pairs
/// carry no state that a kept or discarded tick must restore: a stale fat box is checked at the next sync, and the pairs follow from the
/// fat boxes alone.</summary>
internal sealed class SpatialIndex(SolverDiagnostics diagnostics)
{
    /// <summary>The margin every collider carries whatever its motion: the narrowphase margin (D3).</summary>
    public const float Slop = WorkshopConstraintSolver.NarrowphaseMargin;
    private static readonly Vector3 StaticReach = new(Slop);

    private readonly QuadBvh _staticTree = new();
    private readonly QuadBvh _dynamicTree = new();
    private SimCollider?[] _bySlot = [];
    private SpatialTree[] _tree = [];
    private SpatialTree[] _previousTree = [];
    private bool[] _inTree = [];
    private Vector3[] _min = [], _max = [];
    private Vector3[] _fatMin = [], _fatMax = [];
    private float[] _margin = [];
    private bool[] _movingStatic = [];
    private float[] _sampleFixed = [], _sampleScaled = [], _sampleReach = [];
    private int[] _bodyStart = [], _bodyNext = [], _bodyColliders = [];
    private readonly List<int> _staticMembers = new(16);
    private readonly List<int> _dynamicMembers = new(32);
    private readonly List<int> _syncBodies = new(32);
    private readonly List<int> _leaves = new(32);
    private readonly HashSet<(int, int)> _jointed = [];
    private readonly List<int> _hits = new(32);
    private int[] _hitSpare = [];
    /// <summary>The lasting pairs (Physics Core §5.1, life of a pair): every two colliders on different bodies, not both static, whose fat
    /// boxes overlap (a static collider's is T ± <see cref="Slop"/>), ascending, each as its lower slot above its higher slot, so one
    /// number carries the pairs' order. T ± m lies inside the fat box, so every candidate pair is among them.</summary>
    private readonly List<ulong> _pairs = new(64);
    private ulong[] _pairSpare = [];
    /// <summary>The slots inserted into the dynamic tree since the last search for pairs, each once; only these ask the trees.</summary>
    private readonly List<int> _moved = new(32);
    private bool[] _isMoved = [];
    /// <summary>The body and motion each slot had when its pairs were found; a decode that changes one starts the pairs anew.</summary>
    private (int Body, RigidMotionKind Motion)[] _owner = [];
    private int _slots, _previousSlots, _bodySlots;
    private float _originReach, _staticSampleReach, _dynamicSampleReach;
    /// <summary>Per body slot, what its last sync gave to the origin reach and to the dynamic colliders' largest sample reach.</summary>
    private float[] _bodyOriginReach = [], _bodySampleReach = [];
    private bool _built, _syncStored;

    public SolverDiagnostics Diagnostics { get; } = diagnostics;

    /// <summary>The collider at <paramref name="slot"/>, or null when it is absent from the tick.</summary>
    public SimCollider? Collider(int slot) => _bySlot[slot];

    /// <summary>Collider <paramref name="slot"/>'s tight box at the last sync or decode.</summary>
    public void Bounds(int slot, out Vector3 min, out Vector3 max) => (min, max) = (_min[slot], _max[slot]);

    /// <summary>R (D10) at the last sync: the largest distance, over dynamic bodies with an enabled collider, from the body's origin to
    /// the nearest of its enabled colliders' tight boxes. A box containing a body's origin, grown by R, overlaps one of its colliders.</summary>
    public float OriginReach => _originReach;

    /// <summary>Collider <paramref name="slot"/>'s declared sample reach at the last sync or decode (<see cref="DeclareSampleReach"/>):
    /// every point sampled on it lies within this distance of its tight box.</summary>
    public float SampleReach(int slot) => _sampleReach[slot];

    /// <summary>The largest declared sample reach over every collider at the last sync and decode.</summary>
    public float MaxSampleReach => MathF.Max(_staticSampleReach, _dynamicSampleReach);

    /// <summary>The slots of body <paramref name="bodySlot"/>'s colliders, ascending.</summary>
    public ReadOnlySpan<int> BodyColliders(int bodySlot) =>
        (uint)bodySlot < (uint)_bodySlots
            ? _bodyColliders.AsSpan(_bodyStart[bodySlot], _bodyStart[bodySlot + 1] - _bodyStart[bodySlot])
            : [];

    /// <summary>Sizes the slot columns for <paramref name="slots"/> colliders and clears the moving-static marks and declared sample
    /// reaches. The previous tick's slot count is kept so the decode compares and clears every slot either tick used.</summary>
    public void BeginDecode(int slots)
    {
        if (_bySlot.Length < slots)
        {
            var size = Math.Max(slots, 2 * _bySlot.Length);
            Array.Resize(ref _bySlot, size); Array.Resize(ref _tree, size); Array.Resize(ref _previousTree, size);
            Array.Resize(ref _inTree, size); Array.Resize(ref _isMoved, size); Array.Resize(ref _owner, size);
            Array.Resize(ref _min, size); Array.Resize(ref _max, size); Array.Resize(ref _fatMin, size); Array.Resize(ref _fatMax, size);
            Array.Resize(ref _margin, size); Array.Resize(ref _movingStatic, size);
            Array.Resize(ref _sampleFixed, size); Array.Resize(ref _sampleScaled, size); Array.Resize(ref _sampleReach, size);
        }
        (_previousSlots, _slots) = (_slots, slots);
        Array.Clear(_movingStatic, 0, slots);
        Array.Fill(_sampleFixed, NoSamples, 0, slots);
        Array.Clear(_sampleScaled, 0, slots);
    }

    /// <summary>Marks collider <paramref name="slot"/> as moving although its body is static (a gas-shape row changes its radius).
    /// Called between <see cref="BeginDecode"/> and <see cref="Decode"/>.</summary>
    public void MarkMovingStatic(int slot) => _movingStatic[slot] = true;

    /// <summary>Declares that points sampled on collider <paramref name="slot"/> lie within <paramref name="fixedLength"/>, or within
    /// <paramref name="scaledLength"/> times the collider's extent (its kind's containing-ball radius), of its centre; the index keeps
    /// the larger of every declaration as the collider's sample reach. Called between <see cref="BeginDecode"/> and
    /// <see cref="Decode"/>.</summary>
    public void DeclareSampleReach(int slot, float fixedLength, float scaledLength)
    {
        _sampleFixed[slot] = MathF.Max(_sampleFixed[slot], fixedLength);
        _sampleScaled[slot] = MathF.Max(_sampleScaled[slot], scaledLength);
    }

    /// <summary>The tick's decode (D2, D4): each collider's tree, the body→collider ranges and the jointed body pairs (a prismatic or
    /// revolute joint whose collision flag is clear). Every slot this tick or the last one used is compared and cleared, so a world with
    /// fewer slots leaves no collider of the larger one behind. The static tree is rebuilt when its membership or any member's box
    /// changed; the dynamic tree when its membership changed. The first decode builds both. True when the pairs start anew, so no stored
    /// island's neighbours are those it was stored with.</summary>
    public bool Decode(IReadOnlyList<SimCollider> colliders, int bodySlots, IReadOnlyList<SimJoint> prismatics,
        IReadOnlyList<SimRevoluteJoint> revolutes)
    {
        var span = Math.Max(_slots, _previousSlots);
        Array.Copy(_tree, _previousTree, span);
        Array.Clear(_bySlot, 0, span);
        Array.Clear(_tree, 0, span);
        var ownerChanged = false;
        foreach (var collider in colliders)
        {
            var slot = collider.Index;
            _bySlot[slot] = collider;
            var owner = (collider.BodySlot, collider.Body.Motion);
            ownerChanged |= _owner[slot] != owner;
            _owner[slot] = owner;
            _tree[slot] = collider.Body.Motion == RigidMotionKind.Static && collider.Extrusion is null && !_movingStatic[slot]
                ? SpatialTree.Static : SpatialTree.Dynamic;
        }
        var staticChanged = !_built;
        var dynamicChanged = !_built;
        _staticSampleReach = 0f;
        for (var slot = 0; slot < span; slot++)
        {
            var tree = _tree[slot];
            var previous = _previousTree[slot];
            if (tree != previous)
            {
                staticChanged |= tree == SpatialTree.Static || previous == SpatialTree.Static;
                dynamicChanged |= tree == SpatialTree.Dynamic || previous == SpatialTree.Dynamic;
            }
            if (tree != SpatialTree.Static) continue;
            var collider = _bySlot[slot]!;
            TightBounds(collider, out var min, out var max);
            staticChanged |= min != _min[slot] || max != _max[slot];
            (_min[slot], _max[slot], _margin[slot]) = (min, max, Slop);
            _staticSampleReach = MathF.Max(_staticSampleReach, RefreshSampleReach(slot, collider));
        }
        if (staticChanged) RebuildStatic();
        if (dynamicChanged) RebuildDynamic();
        var restarted = staticChanged || dynamicChanged || ownerChanged;
        if (restarted) RestartPairs();
        _built = true;
        DecodeBodies(colliders, bodySlots);
        DecodeJoints(prismatics, revolutes);
        return restarted;
    }

    /// <summary>Refreshes every dynamic-tree collider's pose, tight box and margin, reinserting each leaf whose margin box T ± m has left
    /// its fat box (D4, D5), and takes the origin reach R and the dynamic colliders' largest sample reach in the same pass, body by body.
    /// Each reinsertion is counted on the diagnostics read. A stored island's colliders (Physics Core §5.3, life of an island) keep the
    /// boxes and reaches of their last sync.</summary>
    public void Sync()
    {
        _originReach = 0f;
        _dynamicSampleReach = 0f;
        foreach (var body in _syncBodies)
        {
            if (!_syncStored && _bySlot[BodyColliders(body)[0]]!.Body.Resting is not null)
            {
                TakeReaches(body);
                continue;
            }
            var nearest = float.PositiveInfinity;
            var sampleReach = 0f;
            foreach (var slot in BodyColliders(body))
            {
                if (_tree[slot] != SpatialTree.Dynamic) continue;
                var collider = _bySlot[slot]!;
                WorkshopCollisionKernels.RefreshCollider(collider);
                TightBounds(collider, out var min, out var max);
                var margin = MotionMargin(collider);
                (_min[slot], _max[slot], _margin[slot]) = (min, max, margin);
                if (!Finite(min, max, margin))
                {
                    if (_inTree[slot]) _dynamicTree.Remove(slot);
                    _inTree[slot] = false;
                    continue;
                }
                sampleReach = MathF.Max(sampleReach, RefreshSampleReach(slot, collider));
                if (collider.Body.Motion == RigidMotionKind.Dynamic && collider.Participation != CollisionParticipation.Disabled)
                {
                    var origin = collider.Body.Position;
                    nearest = MathF.Min(nearest, Vector3.Max(Vector3.Max(min - origin, origin - max), Vector3.Zero).Length());
                }
                var reach = new Vector3(margin);
                if (_inTree[slot] && Inside(min - reach, max + reach, _fatMin[slot], _fatMax[slot])) continue;
                if (_inTree[slot]) _dynamicTree.Remove(slot);
                InsertDynamic(slot);
                Diagnostics.RecordReinsertion();
            }
            (_bodyOriginReach[body], _bodySampleReach[body]) = (nearest == float.PositiveInfinity ? 0f : nearest, sampleReach);
            TakeReaches(body);
        }
        _syncStored = false;
    }

    private void TakeReaches(int body)
    {
        _originReach = MathF.Max(_originReach, _bodyOriginReach[body]);
        _dynamicSampleReach = MathF.Max(_dynamicSampleReach, _bodySampleReach[body]);
    }

    /// <summary>Has the next sync refresh the stored islands' colliders too: a discarded tick may have woken and moved them.</summary>
    public void SyncStored() => _syncStored = true;

    /// <summary>Whether <paramref name="resting"/> is stored with its contact on <paramref name="other"/>, a static body's collider that can
    /// change without its body moving: a change of it releases the island before the pairs are read.</summary>
    private static bool StoredOn(SimCollider resting, SimCollider other) =>
        other.Body.Motion == RigidMotionKind.Static && resting.Body.Resting is { } island && island.Touches(other);

    /// <summary>Whether nothing can change <paramref name="collider"/>'s box this substep: it is stored, or static and fixed.</summary>
    private bool IsStill(SimCollider collider) => collider.Body.Resting is not null || _tree[collider.Index] == SpatialTree.Static;

    /// <summary>The substep's candidate pairs (D3): every two colliders whose margin boxes T ± m overlap, on different bodies, at least
    /// one dynamic, both enabled and not a jointed body pair, each as (lower slot, higher slot), sorted by that pair. They are read from
    /// the lasting pairs, once the moved colliders have searched; whatever can change without an insertion is read here each time. A pair
    /// between two stored or fixed static colliders is left out: its contact is stored, or there is none.</summary>
    public void Pairs(List<(SimCollider ColA, SimCollider ColB)> pairs)
    {
        pairs.Clear();
        var visits = SearchMoved() + _pairs.Count;
        foreach (var pair in _pairs)
        {
            var (low, high) = Slots(pair);
            if (!_inTree[low] || !_inTree[high]) continue;
            var (a, b) = (_bySlot[low]!, _bySlot[high]!);
            if ((IsStill(a) && IsStill(b)) || StoredOn(a, b) || StoredOn(b, a)) continue;
            if (a.Participation == CollisionParticipation.Disabled || b.Participation == CollisionParticipation.Disabled) continue;
            var (reachA, reachB) = (new Vector3(_margin[low]), new Vector3(_margin[high]));
            if (!Overlap(_min[low] - reachA, _max[low] + reachA, _min[high] - reachB, _max[high] + reachB)) continue;
            if (_jointed.Contains(BodyPair(a.BodySlot, b.BodySlot))) continue;
            pairs.Add((a, b));
        }
        Diagnostics.RecordVisits(QueryUser.Pairs, visits);
    }

    /// <summary>The one box query (D8): appends to <paramref name="hits"/> the slot of every collider (enabled or not) whose tight box
    /// overlaps the closed box <paramref name="min"/> to <paramref name="max"/>, ascending; each tree candidate tested is a visit of
    /// <paramref name="user"/>.</summary>
    public void Overlapping(Vector3 min, Vector3 max, List<int> hits, QueryUser user)
    {
        var first = hits.Count;
        _hits.Clear();
        _staticTree.Query(min, max, _hits);
        _dynamicTree.Query(min, max, _hits);
        foreach (var slot in _hits)
            if (Overlap(min, max, _min[slot], _max[slot])) hits.Add(slot);
        Ordering.Sort(CollectionsMarshal.AsSpan(hits)[first..], ref _hitSpare, default(Ascending));
        Diagnostics.RecordVisits(user, _hits.Count);
    }

    /// <summary>The box enclosing both trees' leaves (static tight boxes, dynamic fat boxes); false when both are empty.</summary>
    public bool SceneBounds(out Vector3 min, out Vector3 max)
    {
        var anyStatic = _staticTree.Bounds(out var staticMin, out var staticMax);
        var anyDynamic = _dynamicTree.Bounds(out var dynamicMin, out var dynamicMax);
        (min, max) = (Vector3.Min(staticMin, dynamicMin), Vector3.Max(staticMax, dynamicMax));
        return anyStatic || anyDynamic;
    }

    /// <summary>A collider's tight box T (D7 for a plane), by its kind's <see cref="ShapeRoutes"/> row.</summary>
    public static void TightBounds(SimCollider c, out Vector3 min, out Vector3 max) => ShapeRoutes.Row(c.Shape).Bounds(c, out min, out max);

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

    private static bool Finite(Vector3 min, Vector3 max, float margin) =>
        float.IsFinite(min.X + min.Y + min.Z + max.X + max.Y + max.Z + margin);

    private static (int, int) BodyPair(int a, int b) => a < b ? (a, b) : (b, a);

    /// <summary>The declared fixed length of a collider nothing is sampled on; a sample at the collider's centre declares 0.</summary>
    private const float NoSamples = -1f;

    /// <summary>Collider <paramref name="slot"/>'s sample reach at its current extent and tight box, stored and returned: the declared
    /// reach from its centre, plus the centre's distance from the box (an arc's centre lies outside its material's box).</summary>
    private float RefreshSampleReach(int slot, SimCollider collider)
    {
        var declared = _sampleScaled[slot] > 0f
            ? MathF.Max(_sampleFixed[slot], _sampleScaled[slot] * WorkshopCollisionKernels.ColliderExtent(collider))
            : _sampleFixed[slot];
        if (!(declared >= 0f)) return _sampleReach[slot] = 0f;
        var centre = WorkshopCollisionKernels.Partner(collider).Position;
        var outside = Vector3.Max(Vector3.Max(_min[slot] - centre, centre - _max[slot]), Vector3.Zero).Length();
        return _sampleReach[slot] = declared + outside;
    }

    private void RebuildStatic()
    {
        _staticMembers.Clear();
        for (var slot = 0; slot < _slots; slot++)
        {
            if (_tree[slot] != SpatialTree.Static) continue;
            _inTree[slot] = Finite(_min[slot], _max[slot], Slop);
            if (_inTree[slot]) _staticMembers.Add(slot);
        }
        _staticTree.Build(CollectionsMarshal.AsSpan(_staticMembers), _min, _max, _slots);
    }

    private void RebuildDynamic()
    {
        _dynamicMembers.Clear();
        _leaves.Clear();
        for (var slot = 0; slot < _slots; slot++)
        {
            if (_tree[slot] != SpatialTree.Dynamic) continue;
            _dynamicMembers.Add(slot);
            TightBounds(_bySlot[slot]!, out _min[slot], out _max[slot]);
            _margin[slot] = MotionMargin(_bySlot[slot]!);
            var fat = new Vector3(2f * _margin[slot]);
            (_fatMin[slot], _fatMax[slot]) = (_min[slot] - fat, _max[slot] + fat);
            _inTree[slot] = Finite(_min[slot], _max[slot], _margin[slot]);
            if (_inTree[slot]) _leaves.Add(slot);
        }
        _dynamicTree.Build(CollectionsMarshal.AsSpan(_leaves), _fatMin, _fatMax, _slots);
    }

    private void InsertDynamic(int slot)
    {
        var fat = new Vector3(2f * _margin[slot]);
        (_fatMin[slot], _fatMax[slot]) = (_min[slot] - fat, _max[slot] + fat);
        _dynamicTree.Insert(slot, _fatMin[slot], _fatMax[slot]);
        _inTree[slot] = true;
        MarkMoved(slot);
    }

    private void MarkMoved(int slot)
    {
        if (_isMoved[slot]) return;
        _isMoved[slot] = true;
        _moved.Add(slot);
    }

    private void ClearMoved()
    {
        foreach (var slot in _moved) _isMoved[slot] = false;
        _moved.Clear();
    }

    /// <summary>Drops every pair and has every dynamic-tree collider search again.</summary>
    private void RestartPairs()
    {
        _pairs.Clear();
        ClearMoved();
        foreach (var slot in _dynamicMembers) MarkMoved(slot);
    }

    /// <summary>Drops every pair of a moved slot, then has each moved slot search both trees with its fat box; returns the colliders
    /// they met.</summary>
    private int SearchMoved()
    {
        if (_moved.Count == 0) return 0;
        DropPairsOfMoved();
        var visits = 0;
        foreach (var slot in _moved)
        {
            if (!_inTree[slot]) continue;
            _hits.Clear();
            _dynamicTree.Query(_fatMin[slot], _fatMax[slot], _hits);
            // Static leaves hold their tight boxes and every static margin is the slop, so the static cull grows by it.
            _staticTree.Query(_fatMin[slot] - StaticReach, _fatMax[slot] + StaticReach, _hits);
            visits += _hits.Count;
            var (body, motion) = _owner[slot];
            foreach (var other in _hits)
            {
                // Two moved slots find each other; the lower one keeps the pair.
                if (_isMoved[other] && other <= slot) continue;
                if (_owner[other].Body == body) continue;
                if (motion == RigidMotionKind.Static && _owner[other].Motion == RigidMotionKind.Static) continue;
                _pairs.Add(((ulong)(uint)Math.Min(slot, other) << 32) | (uint)Math.Max(slot, other));
            }
        }
        Ordering.Sort(CollectionsMarshal.AsSpan(_pairs), ref _pairSpare, default(Ascending));
        ClearMoved();
        return visits;
    }

    private void DropPairsOfMoved()
    {
        var pairs = CollectionsMarshal.AsSpan(_pairs);
        var kept = 0;
        foreach (var pair in pairs)
        {
            var (low, high) = Slots(pair);
            if (!_isMoved[low] && !_isMoved[high]) pairs[kept++] = pair;
        }
        CollectionsMarshal.SetCount(_pairs, kept);
    }

    private static (int Low, int High) Slots(ulong pair) => ((int)(pair >> 32), (int)(uint)pair);

    /// <summary>The body→collider ranges and the bodies whose colliders the sync visits (each body with a dynamic-tree collider, once).</summary>
    private void DecodeBodies(IReadOnlyList<SimCollider> colliders, int bodySlots)
    {
        _bodySlots = bodySlots;
        if (_bodyStart.Length < bodySlots + 1)
        {
            _bodyStart = new int[bodySlots + 1];
            _bodyNext = new int[bodySlots];
            Array.Resize(ref _bodyOriginReach, bodySlots);
            Array.Resize(ref _bodySampleReach, bodySlots);
        }
        if (_bodyColliders.Length < colliders.Count) _bodyColliders = new int[Math.Max(colliders.Count, 2 * _bodyColliders.Length)];
        Array.Clear(_bodyStart, 0, bodySlots + 1);
        foreach (var collider in colliders) _bodyStart[collider.BodySlot + 1]++;
        for (var body = 0; body < bodySlots; body++) _bodyStart[body + 1] += _bodyStart[body];
        Array.Copy(_bodyStart, _bodyNext, bodySlots);
        for (var slot = 0; slot < _slots; slot++)
            if (_bySlot[slot] is { } collider) _bodyColliders[_bodyNext[collider.BodySlot]++] = slot;
        _syncBodies.Clear();
        for (var body = 0; body < bodySlots; body++)
            foreach (var slot in BodyColliders(body))
                if (_tree[slot] == SpatialTree.Dynamic)
                {
                    _syncBodies.Add(body);
                    break;
                }
    }

    private void DecodeJoints(IReadOnlyList<SimJoint> prismatics, IReadOnlyList<SimRevoluteJoint> revolutes)
    {
        _jointed.Clear();
        foreach (var joint in prismatics) if (joint.Collision == 0) _jointed.Add(BodyPair(joint.A.BodySlot, joint.B.BodySlot));
        foreach (var joint in revolutes) if (joint.Collision == 0) _jointed.Add(BodyPair(joint.A.BodySlot, joint.B.BodySlot));
    }
}
