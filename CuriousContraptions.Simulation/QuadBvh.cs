using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace CuriousContraptions.Simulation;

/// <summary>A 4-wide bounding-volume tree over integer leaves (Physics Core §5.1, ENGINE-SPATIAL-QUERIES D1). Each inner node holds its
/// four children's boxes transposed into six <see cref="Vector128{T}"/> lanes (min x, max x, min y, max y, min z, max z), so a query
/// tests all four children with one compare per lane and reads the hits with <see cref="Vector128.ExtractMostSignificantBits{T}"/>.
/// <see cref="Build"/> builds top-down by binned SAH (each node split twice, into at most four children); <see cref="Insert"/> descends
/// to the child whose surface area grows least, filling a free slot or pairing the chosen leaf with the new one; <see cref="Remove"/>
/// collapses a node left with one child. Every ancestor box is refitted on the changed path. The tree only culls: what a caller
/// reports never depends on the tree's shape, because callers test their exact predicate and sort their results.</summary>
internal sealed class QuadBvh
{
    private const int Empty = int.MinValue;
    private const int Bins = 8;
    private static readonly Vector128<float> NoMin = Vector128.Create(float.PositiveInfinity);
    private static readonly Vector128<float> NoMax = Vector128.Create(float.NegativeInfinity);

    private Vector128<float>[] _lanes = new Vector128<float>[6 * 8];
    private int[] _children = new int[4 * 8];
    private int[] _count = new int[8];
    private int[] _parent = new int[8];
    private int[] _parentSlot = new int[8];
    private int _nodes;
    private readonly Stack<int> _free = new(8);
    private int[] _leafNode = [];
    private int[] _leafSlot = [];
    private int _root = -1;
    private int[] _stack = new int[64];
    private int[] _order = [];
    private Vector3[] _buildMin = [], _buildMax = [];

    /// <summary>Whether <paramref name="leaf"/> is in the tree.</summary>
    public bool Contains(int leaf) => (uint)leaf < (uint)_leafNode.Length && _leafNode[leaf] >= 0;

    /// <summary>Empties the tree and sizes its leaf map for leaves 0 to <paramref name="leafCapacity"/> − 1.</summary>
    public void Clear(int leafCapacity)
    {
        _root = -1;
        _nodes = 0;
        _free.Clear();
        if (_leafNode.Length < leafCapacity)
        {
            _leafNode = new int[leafCapacity];
            _leafSlot = new int[leafCapacity];
        }
        Array.Fill(_leafNode, -1);
    }

    /// <summary>Builds the tree over <paramref name="leaves"/> (each below the capacity given to <see cref="Clear"/>), whose boxes are
    /// <paramref name="min"/>[leaf] to <paramref name="max"/>[leaf], top-down by binned SAH. The same leaves in the same order give the
    /// same tree.</summary>
    public void Build(ReadOnlySpan<int> leaves, Vector3[] min, Vector3[] max, int leafCapacity)
    {
        Clear(leafCapacity);
        if (leaves.IsEmpty) return;
        if (_order.Length < leaves.Length) _order = new int[leaves.Length];
        leaves.CopyTo(_order);
        (_buildMin, _buildMax) = (min, max);
        if (leaves.Length == 1)
        {
            _root = Allocate(-1, 0);
            SetSlot(_root, 0, Leaf(_order[0]), min[_order[0]], max[_order[0]]);
            _count[_root] = 1;
            return;
        }
        _root = BuildRange(0, leaves.Length, out _, out _);
        _parent[_root] = -1;
    }

    /// <summary>Adds <paramref name="leaf"/> with box <paramref name="min"/> to <paramref name="max"/>.</summary>
    public void Insert(int leaf, Vector3 min, Vector3 max)
    {
        if (_root < 0)
        {
            _root = Allocate(-1, 0);
            SetSlot(_root, 0, Leaf(leaf), min, max);
            _count[_root] = 1;
            return;
        }
        var node = _root;
        while (true)
        {
            if (_count[node] < 4)
            {
                SetSlot(node, _count[node]++, Leaf(leaf), min, max);
                Refit(node);
                return;
            }
            var slot = CheapestSlot(node, min, max);
            var child = _children[4 * node + slot];
            if (child >= 0) { node = child; continue; }
            SlotBounds(node, slot, out var oldMin, out var oldMax);
            var pair = Allocate(node, slot);
            SetSlot(pair, 0, child, oldMin, oldMax);
            SetSlot(pair, 1, Leaf(leaf), min, max);
            _count[pair] = 2;
            SetSlot(node, slot, pair, Vector3.Min(oldMin, min), Vector3.Max(oldMax, max));
            Refit(node);
            return;
        }
    }

    /// <summary>Removes <paramref name="leaf"/>; a node left with one child is replaced by that child.</summary>
    public void Remove(int leaf)
    {
        var node = _leafNode[leaf];
        var slot = _leafSlot[leaf];
        _leafNode[leaf] = -1;
        var last = --_count[node];
        if (slot != last)
        {
            SlotBounds(node, last, out var movedMin, out var movedMax);
            SetSlot(node, slot, _children[4 * node + last], movedMin, movedMax);
        }
        ClearSlot(node, last);
        if (node == _root)
        {
            if (_count[node] == 0) { Release(node); _root = -1; }
            else if (_count[node] == 1 && _children[4 * node] >= 0)
            {
                _root = _children[4 * node];
                _parent[_root] = -1;
                Release(node);
            }
            return;
        }
        if (_count[node] == 1)
        {
            var parent = _parent[node];
            var parentSlot = _parentSlot[node];
            SlotBounds(node, 0, out var onlyMin, out var onlyMax);
            SetSlot(parent, parentSlot, _children[4 * node], onlyMin, onlyMax);
            Release(node);
            Refit(parent);
            return;
        }
        Refit(node);
    }

    /// <summary>Appends to <paramref name="hits"/> every leaf whose box overlaps <paramref name="min"/> to <paramref name="max"/>
    /// (closed boxes), in traversal order.</summary>
    public void Query(Vector3 min, Vector3 max, List<int> hits)
    {
        if (_root < 0) return;
        var (qMinX, qMaxX) = (Vector128.Create(min.X), Vector128.Create(max.X));
        var (qMinY, qMaxY) = (Vector128.Create(min.Y), Vector128.Create(max.Y));
        var (qMinZ, qMaxZ) = (Vector128.Create(min.Z), Vector128.Create(max.Z));
        var top = 0;
        _stack[top++] = _root;
        while (top > 0)
        {
            var node = _stack[--top];
            var lane = 6 * node;
            var overlap = Vector128.LessThanOrEqual(_lanes[lane], qMaxX) & Vector128.GreaterThanOrEqual(_lanes[lane + 1], qMinX) &
                Vector128.LessThanOrEqual(_lanes[lane + 2], qMaxY) & Vector128.GreaterThanOrEqual(_lanes[lane + 3], qMinY) &
                Vector128.LessThanOrEqual(_lanes[lane + 4], qMaxZ) & Vector128.GreaterThanOrEqual(_lanes[lane + 5], qMinZ);
            var bits = Vector128.ExtractMostSignificantBits(overlap);
            for (var slot = 0; slot < _count[node]; slot++)
            {
                if ((bits & (1u << slot)) == 0) continue;
                var child = _children[4 * node + slot];
                if (child < 0) { hits.Add(-child - 1); continue; }
                if (top == _stack.Length) Array.Resize(ref _stack, 2 * _stack.Length);
                _stack[top++] = child;
            }
        }
    }

    /// <summary>The box enclosing every leaf; false when the tree is empty.</summary>
    public bool Bounds(out Vector3 min, out Vector3 max)
    {
        min = new(float.PositiveInfinity); max = new(float.NegativeInfinity);
        if (_root < 0) return false;
        NodeBounds(_root, out min, out max);
        return true;
    }

    private int BuildRange(int start, int count, out Vector3 min, out Vector3 max)
    {
        if (count == 1)
        {
            var leaf = _order[start];
            (min, max) = (_buildMin[leaf], _buildMax[leaf]);
            return Leaf(leaf);
        }
        Span<int> starts = stackalloc int[5];
        var groups = 0;
        if (count <= 4)
        {
            for (var i = 0; i < count; i++) starts[groups++] = start + i;
        }
        else
        {
            var mid = Split(start, count);
            var left = mid - start > 1 ? Split(start, mid - start) : mid;
            var right = start + count - mid > 1 ? Split(mid, start + count - mid) : start + count;
            starts[groups++] = start;
            if (left != start && left != mid) starts[groups++] = left;
            starts[groups++] = mid;
            if (right != mid && right != start + count) starts[groups++] = right;
        }
        starts[groups] = start + count;
        var node = Allocate(-1, 0);
        min = new(float.PositiveInfinity); max = new(float.NegativeInfinity);
        for (var g = 0; g < groups; g++)
        {
            var child = BuildRange(starts[g], starts[g + 1] - starts[g], out var childMin, out var childMax);
            SetSlot(node, g, child, childMin, childMax);
            min = Vector3.Min(min, childMin); max = Vector3.Max(max, childMax);
        }
        _count[node] = groups;
        return node;
    }

    /// <summary>Partitions <c>_order[start .. start + count)</c> (count at least 2) at the binned-SAH plane on the widest centroid axis
    /// and returns the first index of the right part, which is strictly inside the range.</summary>
    private int Split(int start, int count)
    {
        var lo = new Vector3(float.PositiveInfinity); var hi = new Vector3(float.NegativeInfinity);
        for (var i = start; i < start + count; i++)
        {
            var centre = Centre(_order[i]);
            lo = Vector3.Min(lo, centre); hi = Vector3.Max(hi, centre);
        }
        var extent = hi - lo;
        var axis = extent.X >= extent.Y && extent.X >= extent.Z ? 0 : extent.Y >= extent.Z ? 1 : 2;
        var width = axis == 0 ? extent.X : axis == 1 ? extent.Y : extent.Z;
        var origin = axis == 0 ? lo.X : axis == 1 ? lo.Y : lo.Z;
        if (!(width > 0f)) return start + count / 2;
        Span<int> binCount = stackalloc int[Bins];
        Span<Vector3> binMin = stackalloc Vector3[Bins];
        Span<Vector3> binMax = stackalloc Vector3[Bins];
        binMin.Fill(new(float.PositiveInfinity)); binMax.Fill(new(float.NegativeInfinity));
        for (var i = start; i < start + count; i++)
        {
            var leaf = _order[i];
            var bin = BinOf(leaf, axis, origin, width);
            binCount[bin]++;
            binMin[bin] = Vector3.Min(binMin[bin], _buildMin[leaf]);
            binMax[bin] = Vector3.Max(binMax[bin], _buildMax[leaf]);
        }
        Span<float> rightCost = stackalloc float[Bins];
        var (rMin, rMax, rCount) = (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity), 0);
        for (var b = Bins - 1; b > 0; b--)
        {
            rMin = Vector3.Min(rMin, binMin[b]); rMax = Vector3.Max(rMax, binMax[b]); rCount += binCount[b];
            rightCost[b] = rCount == 0 ? float.NaN : Area(rMin, rMax) * rCount;
        }
        var (lMin, lMax, lCount) = (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity), 0);
        var best = -1; var bestCost = float.PositiveInfinity;
        for (var b = 0; b < Bins - 1; b++)
        {
            lMin = Vector3.Min(lMin, binMin[b]); lMax = Vector3.Max(lMax, binMax[b]); lCount += binCount[b];
            if (lCount == 0 || lCount == count) continue;
            var cost = Area(lMin, lMax) * lCount + rightCost[b + 1];
            if (cost < bestCost) { bestCost = cost; best = b; }
        }
        if (best < 0) return start + count / 2;
        var write = start;
        for (var i = start; i < start + count; i++)
        {
            if (BinOf(_order[i], axis, origin, width) > best) continue;
            (_order[write], _order[i]) = (_order[i], _order[write]);
            write++;
        }
        return write;
    }

    private Vector3 Centre(int leaf) => .5f * (_buildMin[leaf] + _buildMax[leaf]);

    private int BinOf(int leaf, int axis, float origin, float width)
    {
        var centre = Centre(leaf);
        var value = axis == 0 ? centre.X : axis == 1 ? centre.Y : centre.Z;
        return Math.Clamp((int)((value - origin) / width * Bins), 0, Bins - 1);
    }

    private int CheapestSlot(int node, Vector3 min, Vector3 max)
    {
        var best = 0; var bestGrowth = float.PositiveInfinity;
        for (var slot = 0; slot < 4; slot++)
        {
            SlotBounds(node, slot, out var childMin, out var childMax);
            var growth = Area(Vector3.Min(childMin, min), Vector3.Max(childMax, max)) - Area(childMin, childMax);
            if (growth < bestGrowth) { bestGrowth = growth; best = slot; }
        }
        return best;
    }

    private static float Area(Vector3 min, Vector3 max)
    {
        var d = Vector3.Max(max - min, Vector3.Zero);
        return d.X * d.Y + d.Y * d.Z + d.Z * d.X;
    }

    private static int Leaf(int leaf) => -leaf - 1;

    private void Refit(int node)
    {
        while (node != _root)
        {
            var parent = _parent[node];
            NodeBounds(node, out var min, out var max);
            WriteLanes(parent, _parentSlot[node], min, max);
            node = parent;
        }
    }

    private void NodeBounds(int node, out Vector3 min, out Vector3 max)
    {
        var lane = 6 * node;
        min = new(Least(_lanes[lane]), Least(_lanes[lane + 2]), Least(_lanes[lane + 4]));
        max = new(Most(_lanes[lane + 1]), Most(_lanes[lane + 3]), Most(_lanes[lane + 5]));
    }

    private static float Least(Vector128<float> v) => MathF.Min(MathF.Min(v[0], v[1]), MathF.Min(v[2], v[3]));
    private static float Most(Vector128<float> v) => MathF.Max(MathF.Max(v[0], v[1]), MathF.Max(v[2], v[3]));

    private void SlotBounds(int node, int slot, out Vector3 min, out Vector3 max)
    {
        var lane = 6 * node;
        min = new(_lanes[lane][slot], _lanes[lane + 2][slot], _lanes[lane + 4][slot]);
        max = new(_lanes[lane + 1][slot], _lanes[lane + 3][slot], _lanes[lane + 5][slot]);
    }

    private void SetSlot(int node, int slot, int child, Vector3 min, Vector3 max)
    {
        _children[4 * node + slot] = child;
        WriteLanes(node, slot, min, max);
        if (child < 0) { _leafNode[-child - 1] = node; _leafSlot[-child - 1] = slot; }
        else { _parent[child] = node; _parentSlot[child] = slot; }
    }

    private void ClearSlot(int node, int slot)
    {
        _children[4 * node + slot] = Empty;
        WriteLanes(node, slot, new(float.PositiveInfinity), new(float.NegativeInfinity));
    }

    private void WriteLanes(int node, int slot, Vector3 min, Vector3 max)
    {
        var lane = 6 * node;
        _lanes[lane] = _lanes[lane].WithElement(slot, min.X);
        _lanes[lane + 1] = _lanes[lane + 1].WithElement(slot, max.X);
        _lanes[lane + 2] = _lanes[lane + 2].WithElement(slot, min.Y);
        _lanes[lane + 3] = _lanes[lane + 3].WithElement(slot, max.Y);
        _lanes[lane + 4] = _lanes[lane + 4].WithElement(slot, min.Z);
        _lanes[lane + 5] = _lanes[lane + 5].WithElement(slot, max.Z);
    }

    private int Allocate(int parent, int parentSlot)
    {
        int node;
        if (_free.Count > 0) node = _free.Pop();
        else
        {
            node = _nodes++;
            if (node == _count.Length)
            {
                var size = 2 * node;
                Array.Resize(ref _lanes, 6 * size);
                Array.Resize(ref _children, 4 * size);
                Array.Resize(ref _count, size);
                Array.Resize(ref _parent, size);
                Array.Resize(ref _parentSlot, size);
            }
        }
        for (var lane = 0; lane < 6; lane += 2) { _lanes[6 * node + lane] = NoMin; _lanes[6 * node + lane + 1] = NoMax; }
        for (var slot = 0; slot < 4; slot++) _children[4 * node + slot] = Empty;
        _count[node] = 0;
        _parent[node] = parent;
        _parentSlot[node] = parentSlot;
        return node;
    }

    private void Release(int node) => _free.Push(node);
}
