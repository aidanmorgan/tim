using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The dynamic bodies L5 partitions, by handle in ascending order: each body's inverse mass, world principal frame, inverse
/// principal moments, current velocity (after the substep's loads) and substep-start velocity (before them). L5 reads it and S writes
/// velocities back from the kernel's Δv; L7's restitution energy cap reads the start velocity and the gravity work.</summary>
internal sealed class RowBodyTable
{
    public int Count;
    public uint[] Handle = [];
    public float[] InverseMass = [];
    public Quaternion[] PrincipalFrame = [];
    public Vector3[] InverseMoments = [], Velocity = [], Spin = [], StartVelocity = [], StartSpin = [];
    /// <summary>Each body's gravity work over the substep's displacement, m·g·Δx (J): 0 at L4, where nothing has moved, and written by
    /// L7 once it has integrated the substep's positions, before PostBounce, whose energy cap reads it.</summary>
    public float[] GravityWork = [];

    public void Clear() => Count = 0;

    /// <summary>Adds a body: <paramref name="velocity"/> and <paramref name="spin"/> after the substep's loads, and
    /// <paramref name="startVelocity"/> and <paramref name="startSpin"/> at the substep's start before them (equal to the former when
    /// no load acts).</summary>
    public int Add(uint handle, float inverseMass, Quaternion principalFrame, Vector3 inverseMoments, Vector3 velocity, Vector3 spin,
        Vector3 startVelocity, Vector3 startSpin)
    {
        if (Count > 0 && Handle[Count - 1] >= handle) throw new ArgumentException("Row bodies are added in ascending handle order.");
        var i = Count++;
        Grow(ref Handle, Count); Grow(ref InverseMass, Count); Grow(ref PrincipalFrame, Count); Grow(ref InverseMoments, Count);
        Grow(ref Velocity, Count); Grow(ref Spin, Count); Grow(ref StartVelocity, Count); Grow(ref StartSpin, Count); Grow(ref GravityWork, Count);
        Handle[i] = handle; InverseMass[i] = inverseMass; PrincipalFrame[i] = principalFrame; InverseMoments[i] = inverseMoments;
        Velocity[i] = velocity; Spin[i] = spin; StartVelocity[i] = startVelocity; StartSpin[i] = startSpin; GravityWork[i] = 0f;
        return i;
    }

    /// <summary>The index of <paramref name="handle"/>, or −1 for a body that is not dynamic.</summary>
    public int IndexOf(uint handle)
    {
        var i = Array.BinarySearch(Handle, 0, Count, handle);
        return i >= 0 ? i : -1;
    }

    /// <summary>The world inverse inertia of body <paramref name="i"/> applied to a torque impulse: Σ_k a_k I_k⁻¹ (a_k · τ) over its
    /// world principal axes (a 0 inverse moment declaring an infinite inertia about that axis).</summary>
    public Vector3 InverseInertia(int i, Vector3 torque)
    {
        var frame = PrincipalFrame[i]; var inverse = InverseMoments[i];
        var x = Vector3.Transform(Vector3.UnitX, frame); var y = Vector3.Transform(Vector3.UnitY, frame);
        var z = Vector3.Transform(Vector3.UnitZ, frame);
        return x * (inverse.X * Vector3.Dot(x, torque)) + y * (inverse.Y * Vector3.Dot(y, torque)) + z * (inverse.Z * Vector3.Dot(z, torque));
    }

    /// <summary>Body <paramref name="i"/>'s kinetic energy at (<paramref name="velocity"/>, <paramref name="spin"/>), ½m|v|² + ½Σ_k I_k
    /// (a_k·ω)², over the axes of finite inertia (an infinite moment's spin no row can change, so no energy cap reads it).</summary>
    public float Kinetic(int i, Vector3 velocity, Vector3 spin) => .5f * (velocity.LengthSquared() / InverseMass[i] + Rotational(i, spin, spin));

    /// <summary>Σ_k I_k (a_k·a)(a_k·b) over body <paramref name="i"/>'s axes of finite inertia: twice the rotational energy when a = b,
    /// the cross term of a rotational energy's expansion otherwise.</summary>
    public float Rotational(int i, Vector3 a, Vector3 b)
    {
        var frame = PrincipalFrame[i]; var inverse = InverseMoments[i];
        var sum = 0f;
        for (var k = 0; k < 3; k++)
        {
            var moment = k == 0 ? inverse.X : k == 1 ? inverse.Y : inverse.Z;
            if (!(moment > 0f)) continue;
            var axis = Vector3.Transform(k == 0 ? Vector3.UnitX : k == 1 ? Vector3.UnitY : Vector3.UnitZ, frame);
            sum += Vector3.Dot(axis, a) * Vector3.Dot(axis, b) / moment;
        }
        return sum;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
}

/// <summary>What one pass's views start from, per body-table index and per table row, set by S before it builds a pass's views: the
/// bodies' pass-start velocities; each sweep row's start impulse (already in those velocities; null for none); each box row's total
/// over the substep's earlier passes after Push (null for none); each exact row's warm activity and bound side; and L7's row mask
/// (null for none).</summary>
internal sealed class RowPassState
{
    public Vector3[] Velocity = [], Spin = [];
    public float[]? StartImpulse, EarlierImpulse;
    public bool[] Active = [];
    public BoxSide[] Side = [];
    public bool[]? Masked;
}

/// <summary>L5 (Physics Core §5.3, layer model): one union-find over the active rows' dynamic bodies into islands, static bodies left
/// unmerged; islands in the order of their lowest dynamic body handle, each island's rows in the canonical row order. It also builds
/// the view of any set of bodies and rows (an island, or an L7 restitution group) for one pass.</summary>
internal sealed class IslandPartition
{
    private int[] _parent = [];
    private bool[] _hasRow = [];
    private int[] _islandOf = [], _islandRoot = [];
    public int IslandCount;
    /// <summary>Island i's bodies (indices into the body table, ascending) and rows (table rows, canonical order).</summary>
    public int[] BodyStart = [], BodyCount = [], RowStart = [], RowCount = [];
    public int[] Bodies = [], Rows = [];
    private int[] _local = [], _normals = [], _viewRow = [], _viewStamp = [];
    private int _stamp;

    public ReadOnlySpan<int> IslandBodies(int island) => Bodies.AsSpan(BodyStart[island], BodyCount[island]);
    public ReadOnlySpan<int> IslandRows(int island) => Rows.AsSpan(RowStart[island], RowCount[island]);

    /// <summary>Partitions <paramref name="table"/>'s rows over <paramref name="bodies"/>; every body without a row is not an island
    /// the kernel solves. The table must be sorted (<see cref="RowTable.Sort"/>).</summary>
    public void Partition(RowTable table, RowBodyTable bodies)
    {
        var n = bodies.Count;
        Grow(ref _parent, n); Grow(ref _islandOf, n); Grow(ref _islandRoot, n);
        for (var i = 0; i < n; i++) _parent[i] = i;
        for (var r = 0; r < table.Count; r++)
        {
            var key = table.CoSolveKey(r);
            if (key.Length == 0) continue;
            var first = bodies.IndexOf(key[0]);
            for (var k = 1; k < key.Length; k++) Union(first, bodies.IndexOf(key[k]));
        }
        // Islands in the order of their lowest dynamic body handle: the body table is in handle order, so the first body met of each
        // root names its island.
        IslandCount = 0;
        Array.Fill(_islandRoot, -1, 0, n);
        Grow(ref _hasRow, n);
        var hasRow = _hasRow.AsSpan(0, n);
        hasRow.Clear();
        for (var r = 0; r < table.Count; r++)
        {
            var key = table.CoSolveKey(r);
            if (key.Length > 0) hasRow[Find(bodies.IndexOf(key[0]))] = true;
        }
        for (var i = 0; i < n; i++)
        {
            var root = Find(i);
            if (!hasRow[root]) { _islandOf[i] = -1; continue; }
            if (_islandRoot[root] < 0) _islandRoot[root] = IslandCount++;
            _islandOf[i] = _islandRoot[root];
        }
        Fill(table, bodies, n);
    }

    private void Fill(RowTable table, RowBodyTable bodies, int n)
    {
        Grow(ref BodyStart, IslandCount); Grow(ref BodyCount, IslandCount); Grow(ref RowStart, IslandCount); Grow(ref RowCount, IslandCount);
        Array.Clear(BodyCount, 0, IslandCount); Array.Clear(RowCount, 0, IslandCount);
        for (var i = 0; i < n; i++) if (_islandOf[i] >= 0) BodyCount[_islandOf[i]]++;
        for (var r = 0; r < table.Count; r++)
        {
            var key = table.CoSolveKey(r);
            if (key.Length > 0) RowCount[_islandOf[bodies.IndexOf(key[0])]]++;
        }
        int bodyAt = 0, rowAt = 0;
        for (var island = 0; island < IslandCount; island++)
        {
            BodyStart[island] = bodyAt; bodyAt += BodyCount[island]; BodyCount[island] = 0;
            RowStart[island] = rowAt; rowAt += RowCount[island]; RowCount[island] = 0;
        }
        Grow(ref Bodies, bodyAt); Grow(ref Rows, rowAt);
        for (var i = 0; i < n; i++)
        {
            var island = _islandOf[i];
            if (island >= 0) Bodies[BodyStart[island] + BodyCount[island]++] = i;
        }
        for (var o = 0; o < table.Count; o++)
        {
            var r = table.Order[o];
            var key = table.CoSolveKey(r);
            if (key.Length == 0) continue;
            var island = _islandOf[bodies.IndexOf(key[0])];
            Rows[RowStart[island] + RowCount[island]++] = r;
        }
    }

    private int Find(int x)
    {
        while (_parent[x] != x) { _parent[x] = _parent[_parent[x]]; x = _parent[x]; }
        return x;
    }

    private void Union(int a, int b)
    {
        a = Find(a); b = Find(b);
        if (a == b) return;
        if (a < b) _parent[b] = a; else _parent[a] = b;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    /// <summary>Builds the view of <paramref name="bodySet"/> (body-table indices, ascending) and <paramref name="rowSet"/> (table rows,
    /// canonical order) for <paramref name="pass"/>: the bodies at the pass-start velocities of <paramref name="state"/>, the rows with
    /// this pass's target, their bound, and the warm state, start and earlier impulses and mask <paramref name="state"/> holds. Every
    /// row's dynamic bodies must lie in the body set, and a <c>Coulomb</c> row's normal rows in the row set.</summary>
    public void BuildView(RowTable table, RowBodyTable bodies, ReadOnlySpan<int> bodySet, ReadOnlySpan<int> rowSet, SolverPass pass,
        float step, RowView view, RowPassState state)
    {
        view.Begin(bodySet.Length, rowSet.Length);
        view.Step = step;
        Grow(ref _local, bodies.Count);
        for (var k = 0; k < bodySet.Length; k++)
        {
            var i = bodySet[k];
            _local[i] = k;
            view.SetBody(k, bodies.Handle[i], bodies.InverseMass[i], bodies.PrincipalFrame[i], bodies.InverseMoments[i],
                state.Velocity[i], state.Spin[i]);
        }
        Grow(ref _viewRow, table.Count); Grow(ref _viewStamp, table.Count);
        _stamp++;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            _viewRow[r] = k; _viewStamp[r] = _stamp;
            AddViewRow(table, bodies, r, pass, view, state);
        }
        // A Coulomb row's normal rows are named by table row; the view names them by view row.
        for (var k = 0; k < view.RowCount; k++)
        {
            var r = rowSet[k];
            if (table.Bound[r] != RowBoundKind.Coulomb) continue;
            Grow(ref _normals, table.NormalCount[r]);
            for (var i = 0; i < table.NormalCount[r]; i++) _normals[i] = ViewRowOf(table.NormalRows[table.NormalStart[r] + i]);
            view.SetNormalRows(k, _normals.AsSpan(0, table.NormalCount[r]), table.NormalShare.AsSpan(table.NormalStart[r], table.NormalCount[r]));
        }
    }

    /// <summary>The view row of <paramref name="tableRow"/> in the view being built.</summary>
    private int ViewRowOf(int tableRow)
    {
        if (_viewStamp[tableRow] == _stamp) return _viewRow[tableRow];
        throw new InvalidOperationException("A Coulomb row names a normal row outside its view.");
    }

    private void AddViewRow(RowTable table, RowBodyTable bodies, int r, SolverPass pass, RowView view, RowPassState state)
    {
        var v = view.AddRow(table.Softness[r], table.Bound[r], table.PassMask[r], table.Target(r, pass));
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
            view.AddEntry(_local[bodies.IndexOf(table.EntryBody[e])], table.EntryTranslation[e], table.EntryAngular[e]);
        view.Error[v] = table.Error[r]; view.Stiffness[v] = table.Stiffness[r]; view.Damping[v] = table.Damping[r];
        view.Lower[v] = table.Lower[r]; view.Upper[v] = table.Upper[r]; view.Coefficient[v] = table.Coefficient[r];
        view.CoulombBlock[v] = table.CoulombBlock[r];
        view.Measure[v] = table.Measure[r]; view.PushCap[v] = table.PushCap[r];
        view.WarmActive[v] = state.Active[r];
        view.WarmSide[v] = state.Side[r];
        view.StartImpulse[v] = state.StartImpulse?[r] ?? 0f;
        view.EarlierImpulse[v] = state.EarlierImpulse?[r] ?? 0f;
        view.Masked[v] = state.Masked?[r] ?? false;
    }
}
