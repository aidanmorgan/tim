namespace CuriousContraptions.Simulation.Rows;

/// <summary>L7's restitution groups (Physics Core §5.6 item 4): each starts from the dynamic bodies of a row that bounces or kicks and
/// closes transitively over every exact row (contact normals, speculative ones included, locks, holds, stops, retentions, ratio,
/// tensile, drive and other box rows) and every <c>Coulomb</c> row (a touched manifold's friction rows, a <c>DrivenSurface</c> row's
/// coordinate source bodies included), so no dynamic body a row of the group touches is held fixed. <c>Declared</c> rows join no
/// group. Groups are in the order of their lowest dynamic body handle; a group's rows are every row of the table whose dynamic bodies
/// lie in it, in the canonical row order.</summary>
internal sealed class RestitutionGroups
{
    private int[] _parent = [], _groupOf = [], _rootGroup = [];
    private bool[] _seeded = [];
    public int GroupCount;
    public int[] BodyStart = [], BodyCount = [], RowStart = [], RowCount = [];
    public int[] Bodies = [], Rows = [];

    public ReadOnlySpan<int> GroupBodies(int group) => Bodies.AsSpan(BodyStart[group], BodyCount[group]);
    public ReadOnlySpan<int> GroupRows(int group) => Rows.AsSpan(RowStart[group], RowCount[group]);

    /// <summary>Forms the groups seeded by <paramref name="seedRows"/> (table rows that bounce or kick). The table must be sorted.</summary>
    public void Form(RowTable table, RowBodyTable bodies, ReadOnlySpan<int> seedRows)
    {
        var n = bodies.Count;
        Grow(ref _parent, n); Grow(ref _groupOf, n); Grow(ref _rootGroup, n); Grow(ref _seeded, n);
        for (var i = 0; i < n; i++) { _parent[i] = i; _seeded[i] = false; }
        for (var r = 0; r < table.Count; r++)
        {
            if (table.Softness[r] == RowSoftness.Declared) continue;
            var key = table.CoSolveKey(r);
            for (var k = 1; k < key.Length; k++) Union(bodies.IndexOf(key[0]), bodies.IndexOf(key[k]));
        }
        foreach (var seed in seedRows)
            foreach (var handle in table.CoSolveKey(seed)) _seeded[Find(bodies.IndexOf(handle))] = true;
        GroupCount = 0;
        Array.Fill(_rootGroup, -1, 0, n);
        for (var i = 0; i < n; i++)
        {
            var root = Find(i);
            if (!_seeded[root]) { _groupOf[i] = -1; continue; }
            if (_rootGroup[root] < 0) _rootGroup[root] = GroupCount++;
            _groupOf[i] = _rootGroup[root];
        }
        Fill(table, bodies, n);
    }

    private void Fill(RowTable table, RowBodyTable bodies, int n)
    {
        Grow(ref BodyStart, GroupCount); Grow(ref BodyCount, GroupCount); Grow(ref RowStart, GroupCount); Grow(ref RowCount, GroupCount);
        Array.Clear(BodyCount, 0, GroupCount); Array.Clear(RowCount, 0, GroupCount);
        for (var i = 0; i < n; i++) if (_groupOf[i] >= 0) BodyCount[_groupOf[i]]++;
        for (var r = 0; r < table.Count; r++) if (GroupOfRow(table, bodies, r) >= 0) RowCount[GroupOfRow(table, bodies, r)]++;
        int bodyAt = 0, rowAt = 0;
        for (var g = 0; g < GroupCount; g++)
        {
            BodyStart[g] = bodyAt; bodyAt += BodyCount[g]; BodyCount[g] = 0;
            RowStart[g] = rowAt; rowAt += RowCount[g]; RowCount[g] = 0;
        }
        Grow(ref Bodies, bodyAt); Grow(ref Rows, rowAt);
        for (var i = 0; i < n; i++) if (_groupOf[i] >= 0) Bodies[BodyStart[_groupOf[i]] + BodyCount[_groupOf[i]]++] = i;
        for (var o = 0; o < table.Count; o++)
        {
            var r = table.Order[o];
            var g = GroupOfRow(table, bodies, r);
            if (g >= 0) Rows[RowStart[g] + RowCount[g]++] = r;
        }
    }

    /// <summary>A row belongs to a group when every one of its dynamic bodies does (a <c>Declared</c> row reaching outside it does not).</summary>
    private int GroupOfRow(RowTable table, RowBodyTable bodies, int r)
    {
        var key = table.CoSolveKey(r);
        if (key.Length == 0) return -1;
        var g = _groupOf[bodies.IndexOf(key[0])];
        for (var k = 1; k < key.Length && g >= 0; k++) if (_groupOf[bodies.IndexOf(key[k])] != g) return -1;
        return g;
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
}
