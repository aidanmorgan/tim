namespace CuriousContraptions.Simulation.Rows;

/// <summary>Equal sharing of redundant loads (Solver Annex, Rank, shared loads). The touching unilateral rows that act on the same bodies
/// can often carry one load in many ways, and the ascent ends with the one its path led to. Where the rows press different friction
/// patches, that choice decides which patch holds how much, so there the rows take, of all these loads, the ones with the least sum of
/// squares. They give every body the same impulse, so no velocity changes. Rows that all press one patch keep the split they have: the
/// patch's bound is their sum, which every split shares. A row without a patch of its own, as a contact without friction, is left out.</summary>
internal sealed partial class ExactRowSolver
{
    /// <summary>The rows by their lowest body, and the group at work.</summary>
    private int[] _bodyRows = [], _nextBodyRow = [], _group = [], _groupBody = [];
    private bool[] _grouped = [], _carries = [];
    /// <summary>The orthonormal columns of the carrying rows' Jacobian, [column · rows + row], and their triangle.</summary>
    private float[] _basis = [], _triangle = [], _along = [], _groupMotion = [], _even = [];
    private bool[] _spans = [];
    private int _groupRows, _groupBodies;

    private void ShareLoads()
    {
        Grow(ref _bodyRows, BodyCount); Grow(ref _nextBodyRow, RowCount); Grow(ref _grouped, RowCount); Grow(ref _group, RowCount);
        Array.Fill(_bodyRows, -1, 0, BodyCount);
        Array.Clear(_grouped, 0, RowCount);
        for (var r = RowCount - 1; r >= 0; r--)
        {
            if (RowPatch[r] < 0 || !IsUnilateral(r) || RowStart[r] == RowStart[r + 1]) continue;
            var lowest = int.MaxValue;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++) lowest = Math.Min(lowest, EntryBody[e]);
            _nextBodyRow[r] = _bodyRows[lowest];
            _bodyRows[lowest] = r;
        }
        for (var b = 0; b < BodyCount; b++)
            for (var first = _bodyRows[b]; first >= 0; first = _nextBodyRow[first])
                if (!_grouped[first] && TakeGroup(first)) ShareGroup();
    }

    /// <summary>The touching rows from <paramref name="first"/> on that act on its bodies and no others. Whether they press several
    /// friction patches and carry load.</summary>
    private bool TakeGroup(int first)
    {
        _groupBodies = RowStart[first + 1] - RowStart[first];
        Grow(ref _groupBody, _groupBodies);
        for (var k = 0; k < _groupBodies; k++) _groupBody[k] = EntryBody[RowStart[first] + k];
        var rows = 0;
        var several = false;
        for (var r = first; r >= 0; r = _nextBodyRow[r])
        {
            if (_grouped[r] || !ActsOnGroup(r)) continue;
            _grouped[r] = true;
            _group[rows++] = r;
            several |= RowPatch[r] != RowPatch[first];
        }
        if (!several) return false;
        _groupRows = 0;
        var loaded = false;
        several = false;
        for (var i = 0; i < rows; i++)
        {
            var r = _group[i];
            if (Slack(r, _v) > SlackTol(r, _v)) continue;
            _group[_groupRows++] = r;
            several |= RowPatch[r] != RowPatch[_group[0]];
            loaded |= _lam[r] > 0f;
        }
        return loaded && several;
    }

    private bool ActsOnGroup(int r)
    {
        if (RowStart[r + 1] - RowStart[r] != _groupBodies) return false;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++) if (GroupColumn(EntryBody[e]) < 0) return false;
        return true;
    }

    private int GroupColumn(int body)
    {
        for (var k = 0; k < _groupBodies; k++) if (_groupBody[k] == body) return k * Dof;
        return -1;
    }

    /// <summary>Moves the group's loads to the least sum of squares with the same impulse. The loads go towards the least squares of the
    /// carrying rows; the first to reach zero stops carrying, and a row joins when the least squares would load it. Every step keeps the
    /// impulse and lowers the sum, so the loads are valid wherever the work limit ends it.</summary>
    private void ShareGroup()
    {
        var m = _groupRows; var n = _groupBodies * Dof;
        Grow(ref _carries, m); Grow(ref _even, m); Grow(ref _basis, m * n); Grow(ref _triangle, n * n); Grow(ref _along, n);
        Grow(ref _groupMotion, n); Grow(ref _spans, n);
        var largest = 0f;
        for (var i = 0; i < m; i++)
        {
            _carries[i] = true;
            _lam[_group[i]] = CommittedLambda(_group[i]);
            largest = MathF.Max(largest, _lam[_group[i]]);
        }
        var rounding = RankTolerance * largest;
        for (var turn = 0; turn < 4 * m; turn++)
        {
            LeastSquares(m, n);
            if (MoveToEven(m, rounding)) continue;
            if (!JoinCarrying(m, n, rounding)) return;
        }
    }

    /// <summary>The least-squares loads of the carrying rows with their present impulse: the part of the loads in the span of the
    /// Jacobian's columns.</summary>
    private void LeastSquares(int m, int n)
    {
        Array.Clear(_triangle, 0, n * n); Array.Clear(_even, 0, m);
        LayColumns(m, n);
        // A column spans a direction of its own when what the earlier ones leave of it is longer than the rank tolerance of the longest
        // column, not of itself. The normals of a tilted surface differ by rounding, about 1e-8, so some columns hold nothing but
        // rounding. Against its own length such a column counts as a direction; the loads must then keep their impulse along it, which
        // holds them at the split they came with.
        var longest = 0f;
        for (var c = 0; c < n; c++) longest = MathF.Max(longest, Length(_basis.AsSpan(c * m, m)));
        for (var c = 0; c < n; c++)
        {
            var column = _basis.AsSpan(c * m, m);
            // Twice: one pass leaves the rounding of a nearly dependent column along the earlier ones.
            for (var pass = 0; pass < 2; pass++) TakeOutEarlier(c, m, n);
            var length = Length(column);
            _spans[c] = length > RankTolerance * longest;
            _along[c] = 0f;
            if (!_spans[c]) continue;
            _triangle[c * n + c] = length;
            for (var i = 0; i < m; i++) column[i] /= length;
            for (var i = 0; i < m; i++) if (_carries[i]) _along[c] += column[i] * _lam[_group[i]];
            for (var i = 0; i < m; i++) _even[i] += _along[c] * column[i];
        }
    }

    /// <summary>The columns of the carrying rows' Jacobian, one for each way a body of the group can move.</summary>
    private void LayColumns(int m, int n)
    {
        Array.Clear(_basis, 0, m * n);
        for (var i = 0; i < m; i++)
        {
            if (!_carries[i]) continue;
            for (var e = RowStart[_group[i]]; e < RowStart[_group[i] + 1]; e++)
                for (var k = 0; k < Dof; k++) _basis[(GroupColumn(EntryBody[e]) + k) * m + i] += _js[e * Dof + k];
        }
    }

    /// <summary>Takes out of column <paramref name="c"/> what lies along the earlier ones, and keeps it in the triangle.</summary>
    private void TakeOutEarlier(int c, int m, int n)
    {
        var column = _basis.AsSpan(c * m, m);
        for (var d = 0; d < c; d++)
        {
            if (!_spans[d]) continue;
            var earlier = _basis.AsSpan(d * m, m);
            var share = Product(earlier, column);
            _triangle[d * n + c] += share;
            for (var i = 0; i < m; i++) column[i] -= share * earlier[i];
        }
    }

    /// <summary>Moves the loads towards the even ones until the first reaches zero; whether one did, and stopped carrying.</summary>
    private bool MoveToEven(int m, float rounding)
    {
        var part = 1f; var first = -1;
        for (var i = 0; i < m; i++)
        {
            if (!_carries[i] || _even[i] >= -rounding) continue;
            var load = _lam[_group[i]];
            var own = load / (load - _even[i]);
            if (own < part) { part = own; first = i; }
        }
        for (var i = 0; i < m; i++)
            if (_carries[i]) _lam[_group[i]] = MathF.Max(0f, _lam[_group[i]] + part * (_even[i] - _lam[_group[i]]));
        if (first < 0) return false;
        _carries[first] = false;
        _lam[_group[first]] = 0f;
        return true;
    }

    /// <summary>The idle row that the even loads' own law, λ = J·u, would load most carries again; false when there is none.</summary>
    private bool JoinCarrying(int m, int n, float rounding)
    {
        for (var c = n - 1; c >= 0; c--)
        {
            _groupMotion[c] = 0f;
            if (!_spans[c]) continue;
            var rest = _along[c];
            for (var d = c + 1; d < n; d++) rest -= _triangle[c * n + d] * _groupMotion[d];
            _groupMotion[c] = rest / _triangle[c * n + c];
        }
        var most = rounding; var join = -1;
        for (var i = 0; i < m; i++)
        {
            if (_carries[i]) continue;
            var load = 0f;
            for (var e = RowStart[_group[i]]; e < RowStart[_group[i] + 1]; e++)
                for (var k = 0; k < Dof; k++) load += _js[e * Dof + k] * _groupMotion[GroupColumn(EntryBody[e]) + k];
            if (load > most) { most = load; join = i; }
        }
        if (join < 0) return false;
        _carries[join] = true;
        return true;
    }

    private static float Product(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var s = 0f;
        for (var i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    private static float Length(ReadOnlySpan<float> a) => MathF.Sqrt(Product(a, a));
}
