using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The sparse Cholesky factor of H = I + Σ w·j·jᵀ, where each j touches a few bodies of six dofs. The graph of the bodies that
/// share a row is ordered by least degree, which gives a tree of <em>fronts</em>: small dense upper triangles over one or more eliminated
/// bodies and the bodies they still meet. A front is made of its own rows and of what its children leave, so a changed row needs only
/// its front and the fronts above it built again, and gives the same numbers as a new factor.</summary>
internal sealed class BlockFactor
{
    /// <summary>The dofs of a body, and the numbers a body takes in a vector given to <see cref="Solve"/> (two lanes are padding).</summary>
    public const int Dof = 6, Stride = 8;

    private int _bodyCount, _words;
    private ulong[] _meets = [], _left = [];
    private int[] _order = [], _position = [], _degree = [], _parent = [], _continues = [], _frontOfPosition = [];
    private int[] _pivots = [], _members = [], _first = [], _frontParent = [], _data = [], _last = [], _child = [], _sibling = [];
    private int[] _bodies = [], _slotInParent = [], _slot = [];
    private float[] _numbers = [], _local = [];
    private bool[] _dirty = [];

    /// <summary>Adds the rows of a front to its zeroed upper triangle, whose rows are <c>width</c> numbers apart.</summary>
    public delegate void RowAdder(int front, Span<float> triangle, int width);

    public int FrontCount { get; private set; }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }

    // ------------------------------------------------------------------ the graph
    public void BeginGraph(int bodies)
    {
        _bodyCount = bodies; _words = (bodies + 63) >> 6;
        Grow(ref _meets, bodies * _words);
        Array.Clear(_meets, 0, bodies * _words);
    }

    public void Join(int a, int b)
    {
        if (a == b) return;
        _meets[a * _words + (b >> 6)] |= 1UL << (b & 63);
        _meets[b * _words + (a >> 6)] |= 1UL << (a & 63);
    }

    public void EndGraph()
    {
        var n = _bodyCount;
        Grow(ref _order, n); Grow(ref _position, n); Grow(ref _degree, n); Grow(ref _left, _words);
        for (var w = 0; w < _words; w++) _left[w] = w < n >> 6 ? ulong.MaxValue : (1UL << (n & 63)) - 1;
        for (var x = 0; x < n; x++) _degree[x] = Degree(x);
        for (var k = 0; k < n; k++) Eliminate(k, LeastDegree());
        FindFronts();
        PlaceFronts();
    }

    private int Degree(int x)
    {
        var d = 0;
        for (var w = 0; w < _words; w++) d += BitOperations.PopCount(_meets[x * _words + w] & _left[w]);
        return d;
    }

    private int LeastDegree()
    {
        var best = -1; var least = int.MaxValue;
        for (var w = 0; w < _words; w++)
            for (var bits = _left[w]; bits != 0; bits &= bits - 1)
            {
                var x = (w << 6) + BitOperations.TrailingZeroCount(bits);
                if (_degree[x] < least) { best = x; least = _degree[x]; }
            }
        return best;
    }

    /// <summary>Takes body x out as the k-th: the bodies it still meets now all meet each other. Its own row keeps them.</summary>
    private void Eliminate(int k, int x)
    {
        _order[k] = x; _position[x] = k;
        _left[x >> 6] &= ~(1UL << (x & 63));
        var row = _meets.AsSpan(x * _words, _words);
        for (var w = 0; w < _words; w++) row[w] &= _left[w];
        for (var w = 0; w < _words; w++)
            for (var bits = row[w]; bits != 0; bits &= bits - 1)
            {
                var y = (w << 6) + BitOperations.TrailingZeroCount(bits);
                var other = _meets.AsSpan(y * _words, _words);
                for (var v = 0; v < other.Length; v++) other[v] |= row[v];
                other[y >> 6] &= ~(1UL << (y & 63));
                _degree[y] = Degree(y);
            }
    }

    /// <summary>Each position's parent is the first body it meets that goes later. A position whose parent meets the same bodies less
    /// itself shares its front.</summary>
    private void FindFronts()
    {
        var n = _bodyCount;
        Grow(ref _parent, n); Grow(ref _continues, n);
        Array.Fill(_continues, -1, 0, n);
        for (var k = 0; k < n; k++)
        {
            var parent = int.MaxValue;
            for (var w = 0; w < _words; w++)
                for (var bits = _meets[_order[k] * _words + w]; bits != 0; bits &= bits - 1)
                    parent = Math.Min(parent, _position[(w << 6) + BitOperations.TrailingZeroCount(bits)]);
            _parent[k] = parent == int.MaxValue ? -1 : parent;
            if (_parent[k] >= 0 && _degree[_order[k]] == _degree[_order[parent]] + 1) _continues[parent] = k;
        }
    }

    private void PlaceFronts()
    {
        var n = _bodyCount;
        Grow(ref _frontOfPosition, n); Grow(ref _slot, n); Grow(ref _dirty, n);
        Grow(ref _pivots, n); Grow(ref _members, n); Grow(ref _first, n); Grow(ref _frontParent, n); Grow(ref _data, n); Grow(ref _last, n);
        Grow(ref _child, n); Grow(ref _sibling, n);
        FrontCount = 0;
        int bodies = 0, numbers = 0, widest = 0;
        for (var k = 0; k < n; k++)
        {
            if (_parent[k] >= 0 && _continues[_parent[k]] == k) continue;
            var f = FrontCount++;
            _last[f] = k; _first[f] = bodies; _data[f] = numbers;
            ListBodies(f, k);
            bodies += _members[f];
            numbers += Width(f) * _members[f] * Dof;
            widest = Math.Max(widest, Width(f));
        }
        Grow(ref _numbers, numbers); Grow(ref _local, widest); Grow(ref _slotInParent, bodies);
        LinkFronts();
    }

    /// <summary>A front's bodies: those it eliminates, in their order, then those it meets, in theirs.</summary>
    private void ListBodies(int f, int last)
    {
        var pivots = 0;
        for (var p = last; p >= 0; p = _continues[p]) { pivots++; _frontOfPosition[p] = f; }
        _pivots[f] = pivots; _members[f] = pivots + _degree[_order[last]];
        var first = _first[f];
        if (_bodies.Length < first + _members[f]) Array.Resize(ref _bodies, Math.Max(first + _members[f], 2 * _bodies.Length));
        var at = first + pivots;
        for (var p = last; p >= 0; p = _continues[p]) _bodies[--at] = _order[p];
        at = first + pivots;
        for (var w = 0; w < _words; w++)
            for (var bits = _meets[_order[last] * _words + w]; bits != 0; bits &= bits - 1)
            {
                var x = (w << 6) + BitOperations.TrailingZeroCount(bits);
                var i = at++;
                for (; i > first + pivots && _position[_bodies[i - 1]] > _position[x]; i--) _bodies[i] = _bodies[i - 1];
                _bodies[i] = x;
            }
    }

    private void LinkFronts()
    {
        Array.Fill(_child, -1, 0, FrontCount);
        for (var f = FrontCount - 1; f >= 0; f--)
        {
            var parent = _parent[_last[f]];
            var g = _frontParent[f] = parent < 0 ? -1 : _frontOfPosition[parent];
            if (g < 0) continue;
            _sibling[f] = _child[g]; _child[g] = f;
        }
        for (var g = 0; g < FrontCount; g++)
        {
            for (var i = 0; i < _members[g]; i++) _slot[_bodies[_first[g] + i]] = i;
            for (var f = _child[g]; f >= 0; f = _sibling[f])
                for (var i = _pivots[f]; i < _members[f]; i++) _slotInParent[_first[f] + i] = _slot[_bodies[_first[f] + i]];
        }
    }

    /// <summary>The front that eliminates each body.</summary>
    public int FrontOf(int body) => _frontOfPosition[_position[body]];

    /// <summary>When a body is eliminated.</summary>
    public int PositionOf(int body) => _position[body];

    /// <summary>The slot of a body among a front's.</summary>
    public int SlotIn(int front, int body) => _bodies.AsSpan(_first[front], _members[front]).IndexOf(body);

    /// <summary>A front's rows are padded to whole vectors.</summary>
    private int Width(int front) => (_members[front] * Dof + 3) & ~3;

    // ------------------------------------------------------------------ the numbers
    public void MarkAll() => Array.Fill(_dirty, true, 0, FrontCount);
    public void Mark(int front) => _dirty[front] = true;

    /// <summary>Builds each marked front and every front above one.</summary>
    public void Factorise(RowAdder addRows)
    {
        for (var f = 0; f < FrontCount; f++)
        {
            if (!_dirty[f]) continue;
            _dirty[f] = false;
            if (_frontParent[f] >= 0) _dirty[_frontParent[f]] = true;
            int width = Width(f), size = _members[f] * Dof, pivots = _pivots[f] * Dof;
            var triangle = _numbers.AsSpan(_data[f], width * size);
            triangle.Clear();
            for (var i = 0; i < pivots; i++) triangle[i * width + i] = 1f;
            addRows(f, triangle, width);
            for (var c = _child[f]; c >= 0; c = _sibling[c]) AddRest(c, triangle, width);
            for (var start = 0; start < pivots; start += Dof) EliminateBody(ref MemoryMarshal.GetReference(triangle), start, size, width);
        }
    }

    /// <summary>Adds what a child leaves on the bodies it only met.</summary>
    private void AddRest(int child, Span<float> triangle, int width)
    {
        int size = _members[child], from = Width(child);
        var slots = _slotInParent.AsSpan(_first[child], size);
        for (var i = _pivots[child]; i < size; i++)
            for (var j = i; j < size; j++)
            {
                ref var to = ref triangle[slots[i] * Dof * width + slots[j] * Dof];
                ref var rest = ref _numbers[_data[child] + i * Dof * from + j * Dof];
                for (var q = 0; q < Dof; q++)
                {
                    (Vector128.LoadUnsafe(ref to) + Vector128.LoadUnsafe(ref rest)).StoreUnsafe(ref to);
                    (Vector64.LoadUnsafe(ref to, 4) + Vector64.LoadUnsafe(ref rest, 4)).StoreUnsafe(ref to, 4);
                    to = ref Unsafe.Add(ref to, width); rest = ref Unsafe.Add(ref rest, from);
                }
            }
    }

    private static void EliminateBody(ref float triangle, int start, int size, int width)
    {
        ref var top = ref Unsafe.Add(ref triangle, start * width);
        FactorBlock(ref Unsafe.Add(ref top, start), width);
        var end = start + Dof;
        FinishRows(ref top, start, end & ~3, width);
        for (var q = end; q < size; q++) SubtractRows(ref top, ref Unsafe.Add(ref triangle, q * width), q, width);
    }

    /// <summary>The body's own six by six block becomes its triangle, with each pivot's inverse in its place. H is at least the identity
    /// and so is all that elimination leaves of it, so a pivot below one is rounding.</summary>
    private static void FactorBlock(ref float block, int width)
    {
        for (var i = 0; i < Dof; i++)
        {
            ref var row = ref Unsafe.Add(ref block, i * width);
            var inverse = 1f / MathF.Sqrt(MathF.Max(Unsafe.Add(ref row, i), 1f));
            Unsafe.Add(ref row, i) = inverse;
            for (var j = i + 1; j < Dof; j++) Unsafe.Add(ref row, j) *= inverse;
            for (var q = i + 1; q < Dof; q++)
            {
                ref var below = ref Unsafe.Add(ref block, q * width);
                var by = Unsafe.Add(ref row, q);
                for (var j = q; j < Dof; j++) Unsafe.Add(ref below, j) -= by * Unsafe.Add(ref row, j);
            }
        }
    }

    /// <summary>The body's six rows beyond its own block, four columns at a time. The first four can hold the block's own last columns,
    /// which keep what they have.</summary>
    private static void FinishRows(ref float top, int start, int from, int width)
    {
        Span<Vector128<float>> l = stackalloc Vector128<float>[Dof * Dof], x = stackalloc Vector128<float>[Dof];
        for (var i = 0; i < Dof; i++)
        {
            var own = Unsafe.Add(ref top, i * width + start + i);
            l[i * Dof + i] = Vector128.Create(own);
            for (var j = i + 1; j < Dof; j++) l[i * Dof + j] = Vector128.Create(-Unsafe.Add(ref top, i * width + start + j));
        }
        var kept = start + Dof - from;
        for (var c = from; c < width; c += 4)
        {
            for (var i = 0; i < Dof; i++)
            {
                ref var at = ref Unsafe.Add(ref top, i * width + c);
                var was = Vector128.LoadUnsafe(ref at); var value = was;
                for (var k = 0; k < i; k++) value = Vector128.MultiplyAddEstimate(l[k * Dof + i], x[k], value);
                value *= l[i * Dof + i];
                x[i] = value;
                if (c == from && kept > 0) value = Vector128.ConditionalSelect(Vector128.LessThan(Vector128<int>.Indices, Vector128.Create(kept)).AsSingle(), was, value);
                value.StoreUnsafe(ref at);
            }
        }
    }

    /// <summary>Row q loses its products with the six finished rows. A vector may reach a few numbers left of the diagonal, which nothing
    /// reads.</summary>
    private static void SubtractRows(ref float top, ref float row, int q, int width)
    {
        ref var r0 = ref top; ref var r1 = ref Unsafe.Add(ref r0, width); ref var r2 = ref Unsafe.Add(ref r1, width);
        ref var r3 = ref Unsafe.Add(ref r2, width); ref var r4 = ref Unsafe.Add(ref r3, width); ref var r5 = ref Unsafe.Add(ref r4, width);
        var v0 = Vector128.Create(-Unsafe.Add(ref r0, q)); var v1 = Vector128.Create(-Unsafe.Add(ref r1, q));
        var v2 = Vector128.Create(-Unsafe.Add(ref r2, q)); var v3 = Vector128.Create(-Unsafe.Add(ref r3, q));
        var v4 = Vector128.Create(-Unsafe.Add(ref r4, q)); var v5 = Vector128.Create(-Unsafe.Add(ref r5, q));
        for (var j = (nuint)(q & ~3); j < (nuint)width; j += 4)
        {
            var t = Vector128.MultiplyAddEstimate(v0, Vector128.LoadUnsafe(ref r0, j), Vector128.LoadUnsafe(ref row, j));
            t = Vector128.MultiplyAddEstimate(v1, Vector128.LoadUnsafe(ref r1, j), t);
            t = Vector128.MultiplyAddEstimate(v2, Vector128.LoadUnsafe(ref r2, j), t);
            t = Vector128.MultiplyAddEstimate(v3, Vector128.LoadUnsafe(ref r3, j), t);
            t = Vector128.MultiplyAddEstimate(v4, Vector128.LoadUnsafe(ref r4, j), t);
            Vector128.MultiplyAddEstimate(v5, Vector128.LoadUnsafe(ref r5, j), t).StoreUnsafe(ref row, j);
        }
    }

    // ------------------------------------------------------------------ the solve
    /// <summary>x = H⁻¹ x, <see cref="Stride"/> numbers to a body.</summary>
    public void Solve(Span<float> x)
    {
        for (var f = 0; f < FrontCount; f++)
        {
            var width = Gather(f, x);
            ref var row = ref _numbers[_data[f]];
            for (var start = 0; start < _pivots[f] * Dof; start += Dof)
            {
                Down(ref row, start, width);
                row = ref Unsafe.Add(ref row, Dof * width);
            }
            Scatter(f, x, _members[f]);
        }
        for (var f = FrontCount - 1; f >= 0; f--)
        {
            var width = Gather(f, x);
            for (var start = (_pivots[f] - 1) * Dof; start >= 0; start -= Dof) Up(ref _numbers[_data[f] + start * width], start, width);
            Scatter(f, x, _pivots[f]);
        }
    }

    private int Gather(int f, ReadOnlySpan<float> x)
    {
        var bodies = _bodies.AsSpan(_first[f], _members[f]);
        ref var to = ref MemoryMarshal.GetArrayDataReference(_local);
        ref var from = ref MemoryMarshal.GetReference(x);
        foreach (var body in bodies)
        {
            ref var at = ref Unsafe.Add(ref from, body * Stride);
            Vector128.LoadUnsafe(ref at).StoreUnsafe(ref to);
            Vector64.LoadUnsafe(ref at, 4).StoreUnsafe(ref to, 4);
            to = ref Unsafe.Add(ref to, Dof);
        }
        var width = Width(f);
        _local.AsSpan(bodies.Length * Dof, width - bodies.Length * Dof).Clear();
        return width;
    }

    private void Scatter(int f, Span<float> x, int count)
    {
        ref var from = ref MemoryMarshal.GetArrayDataReference(_local);
        ref var to = ref MemoryMarshal.GetReference(x);
        foreach (var body in _bodies.AsSpan(_first[f], count))
        {
            ref var at = ref Unsafe.Add(ref to, body * Stride);
            Vector128.LoadUnsafe(ref from).StoreUnsafe(ref at);
            Vector64.LoadUnsafe(ref from, 4).StoreUnsafe(ref at, 4);
            from = ref Unsafe.Add(ref from, Dof);
        }
    }

    /// <summary>One body of the forward half: its six unknowns, and what they take from all that follow it in the front.</summary>
    private void Down(ref float top, int start, int width)
    {
        ref var y = ref MemoryMarshal.GetArrayDataReference(_local);
        ref var own = ref Unsafe.Add(ref y, start);
        for (var i = 0; i < Dof; i++)
        {
            ref var row = ref Unsafe.Add(ref top, i * width + start);
            var v = Unsafe.Add(ref own, i) *= Unsafe.Add(ref row, i);
            for (var j = i + 1; j < Dof; j++) Unsafe.Add(ref own, j) -= v * Unsafe.Add(ref row, j);
        }
        ref var r0 = ref top; ref var r1 = ref Unsafe.Add(ref r0, width); ref var r2 = ref Unsafe.Add(ref r1, width);
        ref var r3 = ref Unsafe.Add(ref r2, width); ref var r4 = ref Unsafe.Add(ref r3, width); ref var r5 = ref Unsafe.Add(ref r4, width);
        var v0 = Vector128.Create(-own); var v1 = Vector128.Create(-Unsafe.Add(ref own, 1)); var v2 = Vector128.Create(-Unsafe.Add(ref own, 2));
        var v3 = Vector128.Create(-Unsafe.Add(ref own, 3)); var v4 = Vector128.Create(-Unsafe.Add(ref own, 4)); var v5 = Vector128.Create(-Unsafe.Add(ref own, 5));
        var from = start + Dof;
        // Two columns first when the body ends inside a vector.
        if ((from & 3) != 0)
        {
            for (var j = from; j < from + 2; j++)
                for (var i = 0; i < Dof; i++) Unsafe.Add(ref y, j) -= Unsafe.Add(ref own, i) * Unsafe.Add(ref top, i * width + j);
            from += 2;
        }
        for (var j = (nuint)from; j < (nuint)width; j += 4)
        {
            var t = Vector128.MultiplyAddEstimate(v0, Vector128.LoadUnsafe(ref r0, j), Vector128.LoadUnsafe(ref y, j));
            t = Vector128.MultiplyAddEstimate(v1, Vector128.LoadUnsafe(ref r1, j), t);
            t = Vector128.MultiplyAddEstimate(v2, Vector128.LoadUnsafe(ref r2, j), t);
            t = Vector128.MultiplyAddEstimate(v3, Vector128.LoadUnsafe(ref r3, j), t);
            t = Vector128.MultiplyAddEstimate(v4, Vector128.LoadUnsafe(ref r4, j), t);
            Vector128.MultiplyAddEstimate(v5, Vector128.LoadUnsafe(ref r5, j), t).StoreUnsafe(ref y, j);
        }
    }

    /// <summary>One body of the backward half: what the front's later unknowns take from its six, and those.</summary>
    private void Up(ref float top, int start, int width)
    {
        ref var y = ref MemoryMarshal.GetArrayDataReference(_local);
        ref var own = ref Unsafe.Add(ref y, start);
        ref var r0 = ref top; ref var r1 = ref Unsafe.Add(ref r0, width); ref var r2 = ref Unsafe.Add(ref r1, width);
        ref var r3 = ref Unsafe.Add(ref r2, width); ref var r4 = ref Unsafe.Add(ref r3, width); ref var r5 = ref Unsafe.Add(ref r4, width);
        Vector128<float> s0 = default, s1 = default, s2 = default, s3 = default, s4 = default, s5 = default;
        var from = start + Dof; var narrow = (from & 3) != 0;
        for (var j = (nuint)(from + 3 & ~3); j < (nuint)width; j += 4)
        {
            var t = Vector128.LoadUnsafe(ref y, j);
            s0 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r0, j), s0);
            s1 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r1, j), s1);
            s2 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r2, j), s2);
            s3 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r3, j), s3);
            s4 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r4, j), s4);
            s5 = Vector128.MultiplyAddEstimate(t, Vector128.LoadUnsafe(ref r5, j), s5);
        }
        own -= Vector128.Sum(s0); Unsafe.Add(ref own, 1) -= Vector128.Sum(s1); Unsafe.Add(ref own, 2) -= Vector128.Sum(s2);
        Unsafe.Add(ref own, 3) -= Vector128.Sum(s3); Unsafe.Add(ref own, 4) -= Vector128.Sum(s4); Unsafe.Add(ref own, 5) -= Vector128.Sum(s5);
        for (var i = Dof - 1; i >= 0; i--)
        {
            ref var row = ref Unsafe.Add(ref top, i * width + start);
            var v = Unsafe.Add(ref own, i);
            for (var j = i + 1; j < (narrow ? Dof + 2 : Dof); j++) v -= Unsafe.Add(ref own, j) * Unsafe.Add(ref row, j);
            Unsafe.Add(ref own, i) = v * Unsafe.Add(ref row, i);
        }
    }
}
