namespace CuriousContraptions.Simulation.Rows;

/// <summary>L6's exact solve (Physics Core §8, Solver Annex, method steps 1 and 3): the exact rows of one view solved by a sparse
/// direct body-elimination kernel inside a primal active set. The face solve minimises ‖M^½(v − v*)‖ subject to the working set's
/// rows held at their targets; it is a multifrontal elimination of the stacked rows [J_W (hard); √M·I (mass)] over one body
/// order fixed for the whole call (greedy minimum degree on the row graph, fill edges added as each body goes, ties to the lower
/// body index), every transformation confined to one front (a body's six dofs and its uneliminated neighbours):
/// 1. hard rows: row operations on the body's columns, the row pivot chosen by relative remainder, hard rows (bilateral and
///    unilateral) before box rows, rank decided at <see cref="RankTolerance"/> of each row's norm with no regularisation; rows the
///    decision finds dependent pass to the parent front or are dependent members of the face;
/// 2. mass rows (the body's own √M rows and its children's contribution rows): Givens triangularisation by mass class, the
///    later column groups forming the contribution block (the composite inertia in factor form) handed to the parent front;
/// 3. solve: forward right-hand-side replay in elimination order and back-substitution in reverse; multipliers from the leaf-first
///    balance of each body's pivot dofs, mapped back to the rows through the recorded row operations; a face minimiser's solve is
///    followed by one refinement step on the same factor.
/// Phase 1 grows the working set with violated rows (resolving an inconsistent dependent member first); phase 2 releases the
/// least-index member whose multiplier lies outside its bound (Bland) along one direction solve until a row blocks; the final face
/// adds the touching unilateral rows. A work cap, a repeated face or a returned state that breaks the energy certificate ends the
/// solve by the stop rule, which discards the iterate and finishes the same rows by a fixed number of projected sweeps. Body dofs are
/// linear x, y, z in
/// world axes and angular about the body's principal axes; a dof with no inertia (an infinite declared moment) has mass 1 and no
/// Jacobian, so its velocity is the momentum given. Element-free: rows are generic (body, Jacobian) entry lists.</summary>
internal sealed partial class ExactRowSolver
{
    /// <summary>The rank tolerance, 2⁻¹⁴ of a row's norm; Physics Core §8, Solver Annex, Rank, states and derives it.</summary>
    public const float RankTolerance = 6.1035156e-5f;
    /// <summary>The stop rule's projected sweeps over the stopped solve's rows; Solver Annex, Terms, stop rule, states and derives it.</summary>
    public const int StopSweeps = 2;
    /// <summary>2⁻¹⁸: the relative term of the slack tolerance (Solver Annex, Terms), the mass rows' Givens snap and the energy
    /// certificate's tolerance (Solver Annex, stop rule).</summary>
    private const float RoundingTolerance = 3.814697e-6f;
    private const float SnapTolerance = RoundingTolerance;
    /// <summary>The slack tolerance's velocity term, 10⁻⁷ m/s (Solver Annex, Terms).</summary>
    private const float ViolationTolerance = 1e-7f;
    /// <summary>A multiplier's velocity tolerance: λ_r·K_rr beyond it is outside its bound.</summary>
    private const float LambdaVelocityTolerance = 1e-7f;
    private const float Epsilon = 5.96e-8f;
    private const int Dof = 6;

    // ---- input --------------------------------------------------------------------------------------------------------------
    public int BodyCount, RowCount;
    /// <summary>[6·b + k]: the diagonal of M in body dofs (mass three times, then the principal moments).</summary>
    public float[] BodyMass = [];
    /// <summary>[6·b + k]: M v*, the momentum of the solve's start velocity.</summary>
    public float[] Momentum = [];
    /// <summary>Row r's (body, Jacobian) entries are [RowStart[r], RowStart[r + 1]); each entry's six Jacobian terms are at
    /// EntryJ[6·e ..].</summary>
    public int[] RowStart = [], EntryBody = [];
    public float[] EntryJ = [];
    public int EntryCount;
    public float[] RowTarget = [];
    /// <summary>Each row's kind: an equality; a unilateral row, which keeps λ ≥ 0 and J·v ≥ target; or a box row, which keeps
    /// RowLo ≤ λ ≤ RowHi (RowLo ≤ 0 ≤ RowHi), fixed for the whole solve.</summary>
    public ExactRowKind[] RowKind = [];
    public float[] RowLo = [], RowHi = [];
    /// <summary>Warm state on entry and final state on exit: a unilateral row's activity.</summary>
    public bool[] RowActive = [];
    /// <summary>Warm state on entry and final state on exit of a box row: its bound side. A side whose bound is not finite enters
    /// free.</summary>
    public BoxSide[] RowState = [];
    /// <summary>A row's cap on a fitted target (its push cap in Push, +∞ otherwise; Solver Annex, redundant rows).</summary>
    public float[] RowCap = [];

    // ---- output -------------------------------------------------------------------------------------------------------------
    public float[] Velocity = [], Lambda = [];
    /// <summary>The rows of a dependent equality set whose targets conflicted and were replaced by their least-squares fit.</summary>
    public bool[] RowFitted = [];
    /// <summary>Factorisations used by the last solve (work cap 4·(rows + box rows) + 32).</summary>
    public int Factorisations;

    public void Begin(int bodies, int rows)
    {
        BodyCount = bodies; RowCount = rows;
        Grow(ref BodyMass, bodies * Dof); Grow(ref Momentum, bodies * Dof); Grow(ref Velocity, bodies * Dof);
        Grow(ref RowStart, rows + 1); Grow(ref RowTarget, rows); Grow(ref RowKind, rows); Grow(ref RowActive, rows);
        Grow(ref Lambda, rows); Grow(ref RowLo, rows); Grow(ref RowHi, rows); Grow(ref RowState, rows);
        Grow(ref RowCap, rows); Grow(ref RowFitted, rows);
        EntryCount = 0;
        Array.Clear(RowKind, 0, rows); Array.Clear(RowState, 0, rows);
        Array.Clear(RowActive, 0, rows); Array.Clear(RowFitted, 0, rows);
        Array.Fill(RowCap, float.PositiveInfinity, 0, rows);
    }

    public void BeginRow(int r) => RowStart[r] = EntryCount;

    /// <summary>Appends an entry for <paramref name="body"/> to the open row; returns its index (Jacobian at EntryJ[6·e ..], zeroed).</summary>
    public int AddEntry(int body)
    {
        var e = EntryCount++;
        GrowKeep(ref EntryBody, EntryCount); GrowKeep(ref EntryJ, EntryCount * Dof);
        EntryBody[e] = body;
        Array.Clear(EntryJ, e * Dof, Dof);
        return e;
    }

    public void EndRows() => RowStart[RowCount] = EntryCount;

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }
    private static void GrowKeep<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    // ------------------------------------------------------------------ elimination order
    private int[] _order = [], _pos = [];
    /// <summary>The row graph as one bit row per body (<see cref="_words"/> words each), and the bodies not yet eliminated.</summary>
    private ulong[] _adjacency = [], _alive = [];
    private int _words;

    /// <summary>Greedy minimum degree on the row graph, fill edges added as each body goes, ties to the lower body index. Fixed
    /// for the whole solve, so fronts are reused across the active-set loop. The graph is held as bit rows, so a body's degree is a
    /// population count and its fill a word-wise or over its remaining neighbours.</summary>
    private void ComputeOrder()
    {
        var nb = BodyCount;
        var words = _words = (nb + 63) >> 6;
        Grow(ref _order, nb); Grow(ref _pos, nb); Grow(ref _adjacency, nb * words); Grow(ref _alive, words);
        Array.Clear(_adjacency, 0, nb * words);
        for (var w = 0; w < words; w++) _alive[w] = w < nb >> 6 ? ulong.MaxValue : (1UL << (nb & 63)) - 1;
        for (var r = 0; r < RowCount; r++)
            for (var i = RowStart[r]; i < RowStart[r + 1]; i++)
                for (var k = i + 1; k < RowStart[r + 1]; k++)
                {
                    int a = EntryBody[i], b = EntryBody[k];
                    if (a == b) continue;
                    _adjacency[a * words + (b >> 6)] |= 1UL << (b & 63);
                    _adjacency[b * words + (a >> 6)] |= 1UL << (a & 63);
                }
        for (var k = 0; k < nb; k++)
        {
            var best = NextLeastDegree(nb);
            _order[k] = best; _pos[best] = k;
            _alive[best >> 6] &= ~(1UL << (best & 63));
            // Fill: every remaining neighbour of best becomes adjacent to every other remaining neighbour of best.
            for (var w = 0; w < words; w++)
            {
                var neighbours = _adjacency[best * words + w] & _alive[w];
                while (neighbours != 0)
                {
                    var y = (w << 6) + System.Numerics.BitOperations.TrailingZeroCount(neighbours);
                    neighbours &= neighbours - 1;
                    for (var v = 0; v < words; v++) _adjacency[y * words + v] |= _adjacency[best * words + v] & _alive[v];
                    _adjacency[y * words + (y >> 6)] &= ~(1UL << (y & 63));
                }
            }
        }
    }

    private int NextLeastDegree(int nb)
    {
        int best = -1, bestDeg = int.MaxValue;
        for (var x = 0; x < nb; x++)
        {
            if ((_alive[x >> 6] & (1UL << (x & 63))) == 0) continue;
            var deg = 0;
            for (var w = 0; w < _words; w++) deg += System.Numerics.BitOperations.PopCount(_adjacency[x * _words + w] & _alive[w]);
            if (deg < bestDeg) { best = x; bestDeg = deg; }
        }
        return best;
    }

    // ------------------------------------------------------------------ fronts
    /// <summary>A hard row's place in its front's elimination: not yet assigned, a pivot, a row that contributes to the parent front,
    /// or a row the rank decision found dependent.</summary>
    private enum HardRow : sbyte
    {
        Unassigned = -1,
        Pivot = 0,
        Contributing = 1,
        Dependent = 2,
    }

    private sealed class Front
    {
        public int Body, G, Nc;
        public int[] Bodies = new int[4];
        public int Nh, K, NOps, NHC;
        public float[] H = [], HRef = [];
        public int[] HOwner = [], HSrc = [], HPivCol = [], PivSlot = [], OpJ = [], OpP = [], HContrib = [];
        public HardRow[] HState = [];
        public float[] OpL = [];
        public int Ns, NGiv, NP, NSC;
        public float[] S = [], SW = [], Sub = [], GC = [], GS = [];
        public int[] SSrc = [], GR = [], GX = [], SPivSlot = [], SPivCol = [], SPivGroup = [], SContrib = [];
        public bool[] Live = [];
        public int[] Sorted = [];
        public bool[] ColPiv = [];
        public float[] Ht = [], HtMag = [], St = [], Mu = [], MuMag = [];
        public int NRows, NChildren;
        public int[] Rows = [], Children = [];
        /// <summary>The solve whose order and Jacobians the front was built from, and whether the current factorisation rebuilt it.</summary>
        public int Generation = -1;
        public bool Rebuilt;

        public void SetupHard(int nh, int nc)
        {
            Nh = nh; Nc = nc;
            Grow(ref H, nh * nc); Grow(ref HRef, nh); Grow(ref HOwner, nh); Grow(ref HSrc, nh); Grow(ref HState, nh); Grow(ref HPivCol, nh);
            Grow(ref PivSlot, Math.Min(nh, Dof) + 1); Grow(ref HContrib, nh); Grow(ref Ht, nh); Grow(ref HtMag, nh); Grow(ref Mu, nh);
            Grow(ref MuMag, nh);
            Grow(ref OpJ, nh * Dof + 1); Grow(ref OpP, nh * Dof + 1); Grow(ref OpL, nh * Dof + 1);
            Array.Clear(H, 0, nh * nc);
        }

        public void SetupSoft(int ns, int nc)
        {
            Ns = ns;
            Grow(ref S, ns * nc); Grow(ref SW, ns); Grow(ref Sub, ns * Dof + 1); Grow(ref SSrc, ns); Grow(ref Live, ns); Grow(ref Sorted, ns);
            Grow(ref SPivSlot, nc); Grow(ref SPivCol, nc); Grow(ref SPivGroup, nc); Grow(ref SContrib, nc); Grow(ref ColPiv, nc); Grow(ref St, ns);
            Array.Clear(S, 0, ns * nc);
        }

        public int Group(int body)
        {
            for (var g = 0; g < G; g++) if (Bodies[g] == body) return g;
            return -1;
        }

        public void AddBody(int body, int[] pos)
        {
            if (Group(body) >= 0) return;
            if (G == Bodies.Length) Array.Resize(ref Bodies, 2 * G);
            var i = G++;
            while (i > 1 && pos[Bodies[i - 1]] > pos[body]) { Bodies[i] = Bodies[i - 1]; i--; }
            Bodies[i] = body;
        }
    }

    private readonly List<Front> _fronts = [];
    private int[] _frontRowHead = [], _rowNext = [], _childHead = [], _childNext = [], _childSpare = [];
    private float[] _sc = [], _w = [], _rowRef = [], _js = [];
    private bool[] _dep = [];
    private int[] _rows = [];
    private int _m, _n, _kept;
    private float[] _jsPrev = [], _massPrev = [];
    private int[] _rowsPrev = [], _rowStartPrev = [], _entryBodyPrev = [];
    private int _mPrev = -1, _nbPrev = -1, _rowCountPrev = -1, _entryCountPrev = -1;
    private bool _orderChanged = true;
    /// <summary>Counts the solves: a front built in an earlier solve (another order or other Jacobians) is never reused.</summary>
    private int _generation;
    private int[] _orderKey = [];

    /// <summary>Factorises the face of <paramref name="set"/>; reuses the previous factor when the set, the row structure, the
    /// Jacobians, the masses and the order are all unchanged.</summary>
    private bool Build(ReadOnlySpan<bool> set)
    {
        _tabled = false; _swapped = false;
        Factorisations++;
        var nb = BodyCount; var n = _n = nb * Dof;
        ScaleDofs(nb);
        var ne = EntryCount;
        Grow(ref _rows, RowCount); Grow(ref _dep, RowCount); Grow(ref _rowRef, RowCount); Grow(ref _js, ne * Dof);
        var m = 0;
        for (var r = 0; r < RowCount; r++) if (set[r]) _rows[m++] = r;
        _m = m;
        ScaleRows();
        if (SameFactor(m, nb, ne, n))
        {
            Factorisations--;
            for (var k = 0; k < nb; k++) { _fronts[k].Generation = _generation; _fronts[k].Rebuilt = false; }
            return true;
        }
        _mPrev = -1;
        GatherRows(nb, m);
        Array.Clear(_dep, 0, RowCount);
        _kept = 0;
        for (var k = 0; k < nb; k++)
        {
            var f = _fronts[k];
            if (f.Generation == _generation && FrontUnchanged(f, k)) { ReuseFront(f, k); continue; }
            if (!BuildFront(k)) return false;
            f.Generation = _generation; f.Rebuilt = true;
        }
        for (var k = 0; k < nb; k++)
        {
            var f = _fronts[k];
            for (var j = 0; j < f.Nh; j++) if (f.HState[j] == HardRow.Dependent) _dep[f.HOwner[j]] = true;
        }
        Grow(ref _jsPrev, ne * Dof); Grow(ref _massPrev, n); Grow(ref _rowsPrev, m);
        Grow(ref _rowStartPrev, RowCount + 1); Grow(ref _entryBodyPrev, ne);
        Array.Copy(_js, _jsPrev, ne * Dof); Array.Copy(BodyMass, _massPrev, n); Array.Copy(_rows, _rowsPrev, m);
        Array.Copy(RowStart, _rowStartPrev, RowCount + 1); Array.Copy(EntryBody, _entryBodyPrev, ne);
        _mPrev = m; _nbPrev = nb; _rowCountPrev = RowCount; _entryCountPrev = ne; _orderChanged = false;
        return true;
    }

    private void ScaleDofs(int nb)
    {
        Grow(ref _sc, nb * Dof); Grow(ref _w, nb * Dof);
        for (var b = 0; b < nb; b++)
        {
            var mref = MathF.Max(BodyMass[b * Dof], MathF.Max(BodyMass[b * Dof + 1], BodyMass[b * Dof + 2]));
            for (var k = 0; k < Dof; k++)
            {
                var i = b * Dof + k;
                if (k < 3) { _sc[i] = 1f; _w[i] = BodyMass[i]; }
                else { _sc[i] = MathF.Sqrt(BodyMass[i] / mref); _w[i] = mref; }
            }
        }
    }

    private void ScaleRows()
    {
        for (var r = 0; r < RowCount; r++)
        {
            var s2 = 0f;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                for (var k = 0; k < Dof; k++)
                {
                    var a = EntryJ[e * Dof + k] / _sc[EntryBody[e] * Dof + k];
                    _js[e * Dof + k] = a;
                    s2 += a * a;
                }
            _rowRef[r] = MathF.Sqrt(s2);
        }
    }

    private bool SameFactor(int m, int nb, int ne, int n)
    {
        var same = !_orderChanged && m == _mPrev && nb == _nbPrev && RowCount == _rowCountPrev && ne == _entryCountPrev;
        for (var i = 0; same && i < n; i++) same = BodyMass[i] == _massPrev[i];
        for (var i = 0; same && i < m; i++) same = _rows[i] == _rowsPrev[i];
        if (same) same = RowStart.AsSpan(0, RowCount + 1).SequenceEqual(_rowStartPrev.AsSpan(0, RowCount + 1)) &&
            EntryBody.AsSpan(0, ne).SequenceEqual(_entryBodyPrev.AsSpan(0, ne));
        if (same) same = _js.AsSpan(0, ne * Dof).SequenceEqual(_jsPrev.AsSpan(0, ne * Dof));
        return same;
    }

    /// <summary>Each set row belongs to the front of its earliest-eliminated body.</summary>
    private void GatherRows(int nb, int m)
    {
        Grow(ref _frontRowHead, nb); Grow(ref _rowNext, RowCount); Grow(ref _childHead, nb); Grow(ref _childNext, nb);
        Array.Fill(_frontRowHead, -1, 0, nb); Array.Fill(_childHead, -1, 0, nb);
        for (var i = m - 1; i >= 0; i--)
        {
            var r = _rows[i];
            var f = int.MaxValue;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++) f = Math.Min(f, _pos[EntryBody[e]]);
            _rowNext[r] = _frontRowHead[f]; _frontRowHead[f] = r;
        }
        while (_fronts.Count < nb) _fronts.Add(new Front());
    }

    /// <summary>A front is reused across the active-set loop while the working set leaves it unchanged (Solver Annex, elimination):
    /// within one solve its order and Jacobians are fixed, so it is the same front when it holds the same rows, its children are the
    /// same fronts and none of them was rebuilt.</summary>
    private bool FrontUnchanged(Front f, int k)
    {
        if (f.Body != _order[k]) return false;
        var i = 0;
        for (var r = _frontRowHead[k]; r >= 0; r = _rowNext[r], i++) if (i >= f.NRows || f.Rows[i] != r) return false;
        if (i != f.NRows) return false;
        var children = 0;
        for (var c = _childHead[k]; c >= 0; c = _childNext[c], children++)
        {
            if (_fronts[c].Rebuilt) return false;
            var found = false;
            for (var j = 0; j < f.NChildren && !found; j++) found = f.Children[j] == c;
            if (!found) return false;
        }
        return children == f.NChildren;
    }

    /// <summary>Keeps front <paramref name="k"/> as built: its rank and its place as its parent's child, as <see cref="BuildFront"/>
    /// would record them.</summary>
    private void ReuseFront(Front f, int k)
    {
        f.Rebuilt = false;
        _kept += f.K;
        var parent = f.G > 1 ? _pos[f.Bodies[1]] : -1;
        if (parent >= 0) { _childNext[k] = _childHead[parent]; _childHead[parent] = k; }
    }

    private bool BuildFront(int k)
    {
        var f = _fronts[k];
        var body = _order[k];
        f.Body = body; f.G = 0; f.AddBody(body, _pos);
        f.NChildren = 0;
        for (var c = _childHead[k]; c >= 0; c = _childNext[c]) { GrowKeep(ref f.Children, f.NChildren + 1); f.Children[f.NChildren++] = c; }
        Ordering.Sort(f.Children.AsSpan(0, f.NChildren), ref _childSpare, default(Ascending));
        f.NRows = 0;
        var nh = 0;
        for (var r = _frontRowHead[k]; r >= 0; r = _rowNext[r])
        {
            GrowKeep(ref f.Rows, f.NRows + 1); f.Rows[f.NRows++] = r; nh++;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++) f.AddBody(EntryBody[e], _pos);
        }
        var ns = Dof;
        for (var ci = 0; ci < f.NChildren; ci++)
        {
            var ch = _fronts[f.Children[ci]];
            for (var g = 1; g < ch.G; g++) f.AddBody(ch.Bodies[g], _pos);
            nh += ch.NHC; ns += ch.NSC;
        }
        f.SetupHard(nh, f.G * Dof);
        LoadHardRows(f);
        HardEliminate(f);
        f.SetupSoft(ns, f.Nc);
        LoadMassRows(f, body);
        if (!SoftTriangularise(f)) return false;
        var parent = f.G > 1 ? _pos[f.Bodies[1]] : -1;
        if (parent >= 0) { _childNext[k] = _childHead[parent]; _childHead[parent] = k; }
        return true;
    }

    /// <summary>Hard input rows: the front's own rows in row order, then its children's contribution rows.</summary>
    private void LoadHardRows(Front f)
    {
        var nc = f.Nc;
        var j = 0;
        for (var i = 0; i < f.NRows; i++)
        {
            var r = f.Rows[i];
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            {
                var g = f.Group(EntryBody[e]);
                for (var q = 0; q < Dof; q++) f.H[j * nc + g * Dof + q] += _js[e * Dof + q];
            }
            f.HRef[j] = _rowRef[r]; f.HOwner[j] = r; f.HSrc[j] = -1 - r;
            j++;
        }
        for (var ci = 0; ci < f.NChildren; ci++)
        {
            var ch = _fronts[f.Children[ci]];
            for (var i = 0; i < ch.NHC; i++)
            {
                var s = ch.HContrib[i];
                for (var g = 1; g < ch.G; g++)
                {
                    var g2 = f.Group(ch.Bodies[g]);
                    for (var q = 0; q < Dof; q++) f.H[j * nc + g2 * Dof + q] = ch.H[s * ch.Nc + g * Dof + q];
                }
                f.HRef[j] = ch.HRef[s]; f.HOwner[j] = ch.HOwner[s]; f.HSrc[j] = (f.Children[ci] << 16) | i;
                j++;
            }
        }
    }

    /// <summary>Mass rows: the body's own √M rows, then its children's contribution rows.</summary>
    private void LoadMassRows(Front f, int body)
    {
        var nc = f.Nc;
        for (var q = 0; q < Dof; q++)
        {
            var i = body * Dof + q;
            f.S[q * nc + q] = MathF.Sqrt(_w[i]); f.SW[q] = _w[i]; f.SSrc[q] = -1 - q;
        }
        var j = Dof;
        for (var ci = 0; ci < f.NChildren; ci++)
        {
            var ch = _fronts[f.Children[ci]];
            for (var i = 0; i < ch.NSC; i++)
            {
                var s = ch.SContrib[i];
                for (var g = 1; g < ch.G; g++)
                {
                    var g2 = f.Group(ch.Bodies[g]);
                    for (var q = 0; q < Dof; q++) f.S[j * nc + g2 * Dof + q] = ch.S[s * ch.Nc + g * Dof + q];
                }
                f.SW[j] = ch.SW[s]; f.SSrc[j] = (f.Children[ci] << 16) | i;
                j++;
            }
        }
    }

    /// <summary>Row operations on the front body's six columns: relative row pivoting, hard rows before box rows (so a box row
    /// dependent on hard rows is the dependent one), and the geometric rank decision.</summary>
    private void HardEliminate(Front f)
    {
        int nc = f.Nc, nh = f.Nh;
        f.K = 0; f.NOps = 0; f.NHC = 0;
        Span<bool> isP = stackalloc bool[Dof];
        isP.Clear();
        for (var j = 0; j < nh; j++) f.HState[j] = HardRow.Unassigned;
        while (f.K < Dof)
        {
            var best = BestHardPivot(f, isP);
            if (best < 0) break;
            var col = -1; var big = 0f;
            for (var c = 0; c < Dof; c++) if (!isP[c] && MathF.Abs(f.H[best * nc + c]) > big) { big = MathF.Abs(f.H[best * nc + c]); col = c; }
            isP[col] = true;
            f.HState[best] = HardRow.Pivot; f.HPivCol[best] = col; f.PivSlot[f.K++] = best;
            EliminateColumn(f, best, col);
        }
        _kept += f.K;
        for (var j = 0; j < nh; j++)
        {
            if (f.HState[j] != HardRow.Unassigned) continue;
            for (var c = 0; c < Dof; c++) f.H[j * nc + c] = 0f;
            var n2 = 0f;
            for (var c = Dof; c < nc; c++) n2 += f.H[j * nc + c] * f.H[j * nc + c];
            if (f.HRef[j] > 0f && MathF.Sqrt(n2) / f.HRef[j] > RankTolerance) { f.HState[j] = HardRow.Contributing; f.HContrib[f.NHC++] = j; }
            else { f.HState[j] = HardRow.Dependent; for (var c = Dof; c < nc; c++) f.H[j * nc + c] = 0f; }
        }
    }

    private int BestHardPivot(Front f, ReadOnlySpan<bool> isP)
    {
        int nc = f.Nc, nh = f.Nh;
        int best = -1; var bestScore = 0f;
        for (var tier = 0; tier < 2 && !(bestScore > RankTolerance); tier++)
        {
            best = -1; bestScore = 0f;
            for (var j = 0; j < nh; j++)
            {
                if (f.HState[j] != HardRow.Unassigned || IsBox(f.HOwner[j]) != (tier == 1)) continue;
                var r2 = 0f;
                for (var c = 0; c < Dof; c++) if (!isP[c]) r2 += f.H[j * nc + c] * f.H[j * nc + c];
                var s = f.HRef[j] > 0f ? MathF.Sqrt(r2) / f.HRef[j] : 0f;
                if (s > bestScore) { bestScore = s; best = j; }
            }
        }
        return bestScore > RankTolerance ? best : -1;
    }

    private static void EliminateColumn(Front f, int best, int col)
    {
        int nc = f.Nc, nh = f.Nh;
        var piv = f.H[best * nc + col];
        for (var j = 0; j < nh; j++)
        {
            if (j == best) continue;
            var l = f.H[j * nc + col] / piv;
            if (l == 0f) continue;
            for (var c = 0; c < nc; c++) f.H[j * nc + c] -= l * f.H[best * nc + c];
            f.H[j * nc + col] = 0f;
            // The running magnitude of the combination (its rounding scale): the rank decision compares remainders with it.
            f.HRef[j] += MathF.Abs(l) * f.HRef[best];
            GrowKeep(ref f.OpJ, f.NOps + 1); GrowKeep(ref f.OpP, f.NOps + 1); GrowKeep(ref f.OpL, f.NOps + 1);
            f.OpJ[f.NOps] = j; f.OpP[f.NOps] = best; f.OpL[f.NOps] = l; f.NOps++;
        }
    }

    /// <summary>Hard pivot column substitution, then the mass-class Givens triangularisation over the front's column groups.</summary>
    private static bool SoftTriangularise(Front f)
    {
        SubstituteHardColumns(f);
        int ns = f.Ns;
        for (var s = 0; s < ns; s++) f.Sorted[s] = s;
        for (var i = 1; i < ns; i++)
        {
            var x = f.Sorted[i]; var j = i - 1;
            while (j >= 0 && f.SW[f.Sorted[j]] < f.SW[x]) { f.Sorted[j + 1] = f.Sorted[j]; j--; }
            f.Sorted[j + 1] = x;
        }
        f.NGiv = 0; f.NP = 0; f.NSC = 0;
        Array.Clear(f.Live, 0, ns);
        for (var start = 0; start < ns;)
        {
            var end = start + 1;
            while (end < ns && f.SW[f.Sorted[end]] == f.SW[f.Sorted[start]]) end++;
            for (var o = start; o < end; o++) f.Live[f.Sorted[o]] = true;
            var tol = SnapTolerance * MathF.Sqrt(f.SW[f.Sorted[start]]);
            for (var g = 0; g < f.G; g++) TriangulariseGroup(f, start, end, g, tol);
            for (var o = start; o < end; o++) f.Live[f.Sorted[o]] = false;
            start = end;
        }
        for (var pi = 0; pi < f.NP; pi++)
            if (!float.IsFinite(f.S[f.SPivSlot[pi] * f.Nc + f.SPivCol[pi]])) return false;
        return true;
    }

    private static void SubstituteHardColumns(Front f)
    {
        int nc = f.Nc, ns = f.Ns, k = f.K;
        for (var s = 0; s < ns; s++)
            for (var pi = 0; pi < k; pi++)
            {
                var p = f.PivSlot[pi]; var col = f.HPivCol[p];
                var l = f.S[s * nc + col] / f.H[p * nc + col];
                f.Sub[s * k + pi] = l;
                if (l == 0f) continue;
                for (var c = 0; c < nc; c++) f.S[s * nc + c] -= l * f.H[p * nc + c];
                f.S[s * nc + col] = 0f;
            }
        Array.Clear(f.ColPiv, 0, nc);
        for (var pi = 0; pi < k; pi++) f.ColPiv[f.HPivCol[f.PivSlot[pi]]] = true;
    }

    private static void TriangulariseGroup(Front f, int start, int end, int g, float tol)
    {
        var nc = f.Nc;
        for (var pi = 0; pi < f.NP; pi++)
        {
            if (f.SPivGroup[pi] != g) continue;
            for (var o = start; o < end; o++) if (f.Live[f.Sorted[o]]) Givens(f, f.SPivSlot[pi], f.Sorted[o], f.SPivCol[pi]);
        }
        while (true)
        {
            int best = -1; var bestRem = 0f;
            for (var o = start; o < end; o++)
            {
                var x = f.Sorted[o];
                if (!f.Live[x]) continue;
                var r2 = 0f;
                for (var c = g * Dof; c < g * Dof + Dof; c++) if (!f.ColPiv[c]) r2 += f.S[x * nc + c] * f.S[x * nc + c];
                var rem = MathF.Sqrt(r2);
                if (rem > bestRem) { bestRem = rem; best = x; }
            }
            if (best < 0 || !(bestRem > tol))
            {
                for (var o = start; o < end; o++)
                {
                    var x = f.Sorted[o];
                    if (!f.Live[x]) continue;
                    for (var c = g * Dof; c < g * Dof + Dof; c++) if (!f.ColPiv[c]) f.S[x * nc + c] = 0f;
                }
                return;
            }
            var col = -1; var big = 0f;
            for (var c = g * Dof; c < g * Dof + Dof; c++) if (!f.ColPiv[c] && MathF.Abs(f.S[best * nc + c]) > big) { big = MathF.Abs(f.S[best * nc + c]); col = c; }
            f.ColPiv[col] = true; f.Live[best] = false;
            f.SPivSlot[f.NP] = best; f.SPivCol[f.NP] = col; f.SPivGroup[f.NP] = g; f.NP++;
            if (g > 0) f.SContrib[f.NSC++] = best;
            for (var o = start; o < end; o++) if (f.Live[f.Sorted[o]]) Givens(f, best, f.Sorted[o], col);
        }
    }

    /// <summary>Rotates pivot row r with row x so that x's entry in column col becomes exactly 0 (recorded for the replay).</summary>
    private static void Givens(Front f, int r, int x, int col)
    {
        var nc = f.Nc; var s = f.S;
        var a = s[r * nc + col]; var b = s[x * nc + col];
        if (b == 0f) return;
        var h = MathF.Sqrt(a * a + b * b);
        var cs = a / h; var sn = b / h;
        for (var c = 0; c < nc; c++)
        {
            var u = s[r * nc + c]; var w = s[x * nc + c];
            s[r * nc + c] = cs * u + sn * w;
            s[x * nc + c] = cs * w - sn * u;
        }
        s[x * nc + col] = 0f; s[r * nc + col] = h;
        GrowKeep(ref f.GR, f.NGiv + 1); GrowKeep(ref f.GX, f.NGiv + 1); GrowKeep(ref f.GC, f.NGiv + 1); GrowKeep(ref f.GS, f.NGiv + 1);
        f.GR[f.NGiv] = r; f.GX[f.NGiv] = x; f.GC[f.NGiv] = cs; f.GS[f.NGiv] = sn; f.NGiv++;
    }

    // ------------------------------------------------------------------ solves on the built face
    /// <summary>Full: momentum and targets; Direction: momentum J_p and targets 0 (row p's free motion on the face); Unit: the
    /// targets of <see cref="UnitTargets"/> with no momentum (the least-kinetic-energy face motion moving a released row at unit speed); Correction: a Full
    /// solve's residuals as momentum and targets (its refinement step).</summary>
    private enum Rhs { Full, Direction, Unit, Correction }

    private float[] _xv = [], _xl = [], _vs = [], _vsc = [], _acc = [], _g = [], _accMag = [], _xlMag = [], _rho = [], _rhoMag = [];
    private float[] _corrMomentum = [], _corrTarget = [], _xv0 = [], _xl0 = [], _xlMag0 = [], _rho0 = [], _rhoMag0 = [], _g0 = [];

    private float Jac(int r, int body, int k)
    {
        var s = 0f;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++) if (EntryBody[e] == body) s += EntryJ[e * Dof + k];
        return s;
    }

    /// <summary>Solves the built face for the given right-hand side: velocities to _xv and row multipliers to _xl (0 outside the
    /// built set and for dependent rows); a dependent row's model slack to _rho. A Full solve, the face minimiser, is refined once.</summary>
    private void SolveWith(Rhs mode, int dirRow = -1)
    {
        if (mode == Rhs.Full) FaceTargets();
        SolveOnce(mode, dirRow);
        if (mode != Rhs.Full) return;
        Refine();
        TakeFactorLoad();
    }

    /// <summary>One refinement step on the same factor (Solver Annex, elimination): the Full solve's f32 residuals, M v* − M v + Jᵀλ
    /// per dof (v* the momentum given, box bounds included) and t − J v per row of the built set, are solved as a Correction and added
    /// to v and λ. A dependent row keeps the first solve's model slack and every multiplier the magnitude of the terms that formed it.</summary>
    private void Refine()
    {
        var n = _n;
        Grow(ref _corrMomentum, n); Grow(ref _corrTarget, RowCount); Grow(ref _xv0, n); Grow(ref _xl0, RowCount);
        Grow(ref _xlMag0, RowCount); Grow(ref _rho0, RowCount); Grow(ref _rhoMag0, RowCount); Grow(ref _g0, n);
        for (var i = 0; i < n; i++) _corrMomentum[i] = _g[i] - BodyMass[i] * _xv[i];
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            var l = _xl[r];
            if (l != 0f)
                for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                    for (var k = 0; k < Dof; k++) _corrMomentum[EntryBody[e] * Dof + k] += EntryJ[e * Dof + k] * l;
            _corrTarget[r] = _faceTarget[r] - RowVelocity(r, _xv);
        }
        Array.Copy(_xv, _xv0, n); Array.Copy(_xl, _xl0, RowCount); Array.Copy(_xlMag, _xlMag0, RowCount);
        Array.Copy(_rho, _rho0, RowCount); Array.Copy(_rhoMag, _rhoMag0, RowCount); Array.Copy(_g, _g0, n);
        SolveOnce(Rhs.Correction, -1);
        for (var i = 0; i < n; i++) _xv[i] += _xv0[i];
        for (var r = 0; r < RowCount; r++) _xl[r] += _xl0[r];
        Array.Copy(_xlMag0, _xlMag, RowCount); Array.Copy(_rho0, _rho, RowCount); Array.Copy(_rhoMag0, _rhoMag, RowCount);
        Array.Copy(_g0, _g, n);
    }

    private void SolveOnce(Rhs mode, int dirRow)
    {
        var nb = BodyCount; var n = _n;
        Grow(ref _xv, n); Grow(ref _xl, RowCount); Grow(ref _vs, n); Grow(ref _vsc, n); Grow(ref _acc, n); Grow(ref _g, n);
        Grow(ref _rho, RowCount); Grow(ref _rhoMag, RowCount);
        for (var b = 0; b < nb; b++)
            for (var k = 0; k < Dof; k++)
            {
                var i = b * Dof + k;
                var g = mode switch { Rhs.Full => _mom[i], Rhs.Direction => Jac(dirRow, b, k), Rhs.Correction => _corrMomentum[i], _ => 0f };
                _g[i] = g;
                _vs[i] = _sc[i] * g / BodyMass[i];
            }
        for (var k = 0; k < nb; k++) ForwardFront(_fronts[k], mode);
        BackSubstitute(nb);
        for (var i = 0; i < n; i++) _xv[i] = _vsc[i] / _sc[i];
        Multipliers(nb, n);
    }

    private void ForwardFront(Front f, Rhs mode)
    {
        for (var j = 0; j < f.Nh; j++)
        {
            var src = f.HSrc[j];
            if (src < 0)
            {
                var r = -1 - src;
                f.Ht[j] = mode switch { Rhs.Full => _faceTarget[r], Rhs.Unit => _unitTarget[r], Rhs.Correction => _corrTarget[r], _ => 0f };
                f.HtMag[j] = MathF.Abs(f.Ht[j]);
            }
            else { var ch = _fronts[src >> 16]; var s = ch.HContrib[src & 0xFFFF]; f.Ht[j] = ch.Ht[s]; f.HtMag[j] = ch.HtMag[s]; }
        }
        for (var o = 0; o < f.NOps; o++)
        {
            f.Ht[f.OpJ[o]] -= f.OpL[o] * f.Ht[f.OpP[o]];
            f.HtMag[f.OpJ[o]] += MathF.Abs(f.OpL[o]) * f.HtMag[f.OpP[o]];
        }
        for (var j = 0; j < f.Nh; j++)
            if (f.HState[j] == HardRow.Dependent) { _rho[f.HOwner[j]] = -f.Ht[j]; _rhoMag[f.HOwner[j]] = f.HtMag[j]; }
        for (var s = 0; s < f.Ns; s++)
        {
            var src = f.SSrc[s];
            float v;
            if (src < 0) { var i = f.Body * Dof + (-1 - src); v = MathF.Sqrt(_w[i]) * _vs[i]; }
            else { var ch = _fronts[src >> 16]; v = ch.St[ch.SContrib[src & 0xFFFF]]; }
            for (var pi = 0; pi < f.K; pi++) v -= f.Sub[s * f.K + pi] * f.Ht[f.PivSlot[pi]];
            f.St[s] = v;
        }
        for (var o = 0; o < f.NGiv; o++)
        {
            int r = f.GR[o], x = f.GX[o];
            float a = f.St[r], b = f.St[x], cs = f.GC[o], sn = f.GS[o];
            f.St[r] = cs * a + sn * b; f.St[x] = cs * b - sn * a;
        }
    }

    private void BackSubstitute(int nb)
    {
        for (var k = nb - 1; k >= 0; k--)
        {
            var f = _fronts[k]; var nc = f.Nc;
            for (var q = 0; q < Dof; q++) _vsc[f.Body * Dof + q] = 0f;
            for (var pi = f.NP - 1; pi >= 0; pi--)
            {
                if (f.SPivGroup[pi] != 0) continue;
                var s = f.SPivSlot[pi]; var col = f.SPivCol[pi];
                var v = f.St[s];
                for (var g = 0; g < f.G; g++)
                    for (var q = 0; q < Dof; q++)
                    {
                        var c = g * Dof + q;
                        if (c != col) v -= f.S[s * nc + c] * _vsc[f.Bodies[g] * Dof + q];
                    }
                _vsc[f.Body * Dof + col] = v / f.S[s * nc + col];
            }
            for (var pi = 0; pi < f.K; pi++)
            {
                var p = f.PivSlot[pi]; var col = f.HPivCol[p];
                var v = f.Ht[p];
                for (var g = 0; g < f.G; g++)
                    for (var q = 0; q < Dof; q++)
                    {
                        var c = g * Dof + q;
                        if (c != col) v -= f.H[p * nc + c] * _vsc[f.Bodies[g] * Dof + q];
                    }
                _vsc[f.Body * Dof + col] = v / f.H[p * nc + col];
            }
        }
    }

    /// <summary>Leaf-first balance of each body's pivot dofs, mapped back through the row operations. Each multiplier carries the
    /// running magnitude of the terms that formed it, so a sign is decided only beyond a few ε of it.</summary>
    private void Multipliers(int nb, int n)
    {
        Array.Clear(_acc, 0, n); Grow(ref _accMag, n); Array.Clear(_accMag, 0, n); Grow(ref _xlMag, RowCount);
        for (var k = 0; k < nb; k++)
        {
            var f = _fronts[k]; var nc = f.Nc;
            for (var j = 0; j < f.Nh; j++) { f.Mu[j] = 0f; f.MuMag[j] = 0f; }
            for (var pi = 0; pi < f.K; pi++)
            {
                var p = f.PivSlot[pi]; var col = f.HPivCol[p];
                var i = f.Body * Dof + col;
                var force = (BodyMass[i] * _xv[i] - _g[i]) / _sc[i] - _acc[i];
                var hp = f.H[p * nc + col];
                var mu = force / hp;
                var mag = ((MathF.Abs(BodyMass[i] * _xv[i]) + MathF.Abs(_g[i])) / _sc[i] + _accMag[i]) / MathF.Abs(hp);
                f.Mu[p] = mu; f.MuMag[p] = mag;
                for (var g = 1; g < f.G; g++)
                    for (var q = 0; q < Dof; q++)
                    {
                        var h = f.H[p * nc + g * Dof + q];
                        _acc[f.Bodies[g] * Dof + q] += h * mu;
                        _accMag[f.Bodies[g] * Dof + q] += MathF.Abs(h) * mag;
                    }
            }
        }
        Array.Clear(_xl, 0, RowCount); Array.Clear(_xlMag, 0, RowCount);
        for (var k = nb - 1; k >= 0; k--)
        {
            var f = _fronts[k];
            for (var o = f.NOps - 1; o >= 0; o--)
            {
                f.Mu[f.OpP[o]] -= f.OpL[o] * f.Mu[f.OpJ[o]];
                f.MuMag[f.OpP[o]] += MathF.Abs(f.OpL[o]) * f.MuMag[f.OpJ[o]];
            }
            for (var j = 0; j < f.Nh; j++)
            {
                var src = f.HSrc[j];
                if (src < 0) { _xl[-1 - src] = f.Mu[j]; _xlMag[-1 - src] = f.MuMag[j]; }
                else { var ch = _fronts[src >> 16]; var s = ch.HContrib[src & 0xFFFF]; ch.Mu[s] = f.Mu[j]; ch.MuMag[s] = f.MuMag[j]; }
            }
        }
    }

    /// <summary>J·v of row r.</summary>
    public float RowVelocity(int r, ReadOnlySpan<float> v)
    {
        var s = 0f;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            for (var k = 0; k < Dof; k++) s += EntryJ[e * Dof + k] * v[EntryBody[e] * Dof + k];
        return s;
    }

    private float RowVelocityScale(int r, ReadOnlySpan<float> v)
    {
        var s = 0f;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            for (var k = 0; k < Dof; k++) s += MathF.Abs(EntryJ[e * Dof + k] * v[EntryBody[e] * Dof + k]);
        return s;
    }

    /// <summary>The row's free mobility J M⁻¹ Jᵀ.</summary>
    public float Mobility(int r)
    {
        var s = 0f;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            for (var k = 0; k < Dof; k++) s += EntryJ[e * Dof + k] * EntryJ[e * Dof + k] / BodyMass[EntryBody[e] * Dof + k];
        return s;
    }

    // ------------------------------------------------------------------ box rows
    private BoxSide[] _bstate = [];
    /// <summary>M v* plus the fixed impulse Jᵀλ_bound of every box row at a bound.</summary>
    private float[] _mom = [];
    private int _boxCount;

    private bool IsBox(int r) => RowKind[r] == ExactRowKind.Box;

    private bool IsUnilateral(int r) => RowKind[r] == ExactRowKind.Unilateral;

    private float BoxBound(int r) => _bstate[r] switch { BoxSide.Upper => RowHi[r], BoxSide.Lower => RowLo[r], _ => 0f };

    private void BoxMomentum(ReadOnlySpan<bool> set)
    {
        var n = BodyCount * Dof;
        Grow(ref _mom, n);
        Array.Copy(Momentum, _mom, n);
        if (_boxCount == 0) return;
        for (var r = 0; r < RowCount; r++)
        {
            if (!IsBox(r) || set[r]) continue;
            var l = BoxBound(r);
            if (l == 0f) continue;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                for (var k = 0; k < Dof; k++) _mom[EntryBody[e] * Dof + k] += EntryJ[e * Dof + k] * l;
        }
    }

    private bool OneSided(int r) => RowKind[r] != ExactRowKind.Equality;

    /// <summary>Signed slack of a non-member one-sided row: κ(J·v − t), κ = −1 for a box row at its upper bound. Negative = violated.</summary>
    private float Slack(int r, ReadOnlySpan<float> v)
    {
        var s = RowVelocity(r, v) - RowTarget[r];
        return IsBox(r) && _bstate[r] == BoxSide.Upper ? -s : s;
    }

    /// <summary>The slack tolerance (Solver Annex, Terms): 10⁻⁷ m/s × (1 + |target|) + (8 × 5.96·10⁻⁸ + 2⁻¹⁸) Σ|J_k v_k|.</summary>
    private float SlackTol(int r, ReadOnlySpan<float> v) =>
        ViolationTolerance * (1f + MathF.Abs(RowTarget[r])) + (8f * Epsilon + RoundingTolerance) * RowVelocityScale(r, v);

    private float LamTol(int r) => MathF.Max(_lamTol[r], 16f * Epsilon * _xlMag[r]);

    // ------------------------------------------------------------------ the active set
    private bool[] _set = [], _inert = [], _setCertified = [], _noSet = [];
    private float[] _v = [], _lam = [], _lamTol = [], _vCertified = [], _lamFace = [], _stopMobility = [];
    private readonly HashSet<ulong> _history = [], _history2 = [];
    private int _cap;
    private bool _capped, _stalled, _carried, _vIsFaceSolve;

    private ulong Hash(ReadOnlySpan<bool> set)
    {
        var h = 1469598103934665603UL;
        for (var r = 0; r < RowCount; r++)
            h = (h ^ (set[r] ? 1UL : !IsBox(r) ? 2UL : _bstate[r] == BoxSide.Upper ? 3UL : 4UL)) * 1099511628211UL;
        return h;
    }

    /// <summary>Records the face minimiser's multipliers; a box row outside the working set carries its bound.</summary>
    private void TakeMultipliers()
    {
        for (var r = 0; r < RowCount; r++) _lam[r] = IsBox(r) && !_set[r] ? BoxBound(r) : _xl[r];
    }

    /// <summary>Unilateral members the last factorisation found dependent leave the working set, which stays independent.</summary>
    private void PruneDependent(Span<bool> set)
    {
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r] && IsUnilateral(r)) set[r] = false;
        }
    }

    /// <summary>A dependent member whose model slack is inconsistent: box members first (either sign), then unilateral members with a
    /// negative model slack. Returns the least such row, or −1.</summary>
    private int InconsistentDependent()
    {
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r] && IsBox(r) && MathF.Abs(_rho[r]) > ViolationTolerance * (1f + MathF.Abs(RowTarget[r])) + 8f * Epsilon * _rhoMag[r]) return r;
        }
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r] && IsUnilateral(r) && _rho[r] <-(ViolationTolerance * (1f + MathF.Abs(RowTarget[r])) + 8f * Epsilon * _rhoMag[r])) return r;
        }
        return -1;
    }

    private bool AnyViolated(ReadOnlySpan<bool> set, ReadOnlySpan<float> v)
    {
        for (var r = 0; r < RowCount; r++)
            if (!set[r] && OneSided(r) && Slack(r, v) < -SlackTol(r, v)) return true;
        return false;
    }

    private bool Finite()
    {
        for (var i = 0; i < BodyCount * Dof; i++) if (!float.IsFinite(_xv[i])) return false;
        for (var r = 0; r < RowCount; r++) if (!float.IsFinite(_xl[r])) return false;
        return true;
    }

    /// <summary>Solves the view's exact rows: the returned velocity is the final face's, the returned λ the certified face
    /// minimiser's (or, after the stop rule, the sweep's multipliers with the velocity they give).</summary>
    public ExactSolveEnd Solve()
    {
        Factorisations = 0; Swaps = 0; _rowPasses = 0; _capped = false; _stalled = false;
        if (!PrepareSolve()) return ExactSolveEnd.NonFinite;
        var set = _set.AsSpan(0, RowCount);
        if (!Build(set)) return ExactSolveEnd.NonFinite;
        SolveWith(Rhs.Full);
        if (!Finite()) return ExactSolveEnd.NonFinite;
        if (FitRedundantTargets())
        {
            // The fit's direction solves overwrote the face's velocity, multipliers and model slacks: phase 1 starts from the face's own
            // solve, with the fitted targets when the fit changed them.
            SolveWith(Rhs.Full);
            if (!Finite()) return ExactSolveEnd.NonFinite;
        }
        _history.Clear(); _history2.Clear();
        _history.Add(Hash(set));
        while (true)
        {
            var phase1 = PhaseOne(set);
            if (phase1 == Step.Failed) return ExactSolveEnd.NonFinite;
            if (phase1 == Step.Stopped) break;
            var phase2 = PhaseTwo(set);
            if (phase2 == Step.Failed) return ExactSolveEnd.NonFinite;
            if (phase2 == Step.Stopped) break;
            var final = FinalFace(set);
            if (final == Step.Failed) return ExactSolveEnd.NonFinite;
            if (!AnyViolated(_noSet.AsSpan(0, RowCount), _v)) break;
            // Rounding at a tolerance-degenerate exchange left a row violated: phase 1 is re-entered from the returned face; the
            // histories are kept, so a repeated face ends the solve as a stall.
            if (!Build(set)) return ExactSolveEnd.NonFinite;
            SolveWith(Rhs.Full);
            if (!Finite()) return ExactSolveEnd.NonFinite;
        }
        // The energy certificate (Solver Annex, stop rule): a returned face minimiser that breaks the energy bound was solved
        // wrongly, and ends by the stop rule like a stall or a cap stop.
        var uncertified = !_capped && !_stalled && !Certified();
        if (_capped || _stalled || uncertified) StopRule();
        WriteOutput(set);
        return _capped ? ExactSolveEnd.WorkCapStop : _stalled ? ExactSolveEnd.Stall
            : uncertified ? ExactSolveEnd.CertificateStop : ExactSolveEnd.Converged;
    }

    /// <summary>The energy certificate (Solver Annex, stop rule): the returned state, the final face's velocity with the multipliers
    /// the solve would commit, meets E(v) ≤ E(v*) + Σ λ_r t_r within <see cref="RoundingTolerance"/> of the magnitude of the terms
    /// that form it, E the kinetic energy in the solve's dofs and v* = M⁻¹·<see cref="Momentum"/>.</summary>
    private bool Certified()
    {
        var nb = BodyCount * Dof;
        float before = 0f, after = 0f;
        for (var i = 0; i < nb; i++)
        {
            before += .5f * Momentum[i] * Momentum[i] / BodyMass[i];
            after += .5f * BodyMass[i] * _v[i] * _v[i];
        }
        float work = 0f, workMagnitude = 0f;
        for (var r = 0; r < RowCount; r++)
        {
            var w = CommittedLambda(r) * RowTarget[r];
            work += w;
            workMagnitude += MathF.Abs(w);
        }
        return after - before - work <= RoundingTolerance * (before + after + workMagnitude);
    }

    /// <summary>Kernel postcondition 1: the multiplier a row commits, within its bound (a certified multiplier lies within its
    /// tolerance of it).</summary>
    private float CommittedLambda(int r) =>
        RowKind[r] switch
        {
            ExactRowKind.Unilateral => MathF.Max(0f, _lam[r]),
            ExactRowKind.Box => Math.Clamp(_lam[r], RowLo[r], RowHi[r]),
            _ => _lam[r],
        };

    /// <summary>Blocked: the released row has not left yet, and its release goes on.</summary>
    private enum Step { Done, Stopped, Failed, Blocked }

    // ------------------------------------------------------------------ redundant rows
    private int[] _fitDependent = [];
    private float[] _fitA = [], _fitK = [], _fitTarget = [], _fitNormal = [], _fitY = [];

    /// <summary>The redundant-row rule (Solver Annex): when the equality targets of a dependent equality set conflict, the set's rows
    /// take the least-squares fit of all its targets, t̂ minimising Σ (t_r − t̂_r)² / K_rr subject to every dependency holding
    /// (A t̂ = 0, one row of A per dependent row d: J_d − Σ c_i J_i = 0), so t̂ = t − K Aᵀ (A K Aᵀ)⁻¹ A t, then scaled as a whole into
    /// its rows' caps (the push cap in Push), which keeps the dependencies. The dependent rows still carry λ = 0. A dependency on a
    /// unilateral or box row is not an equality set and is left as the rank rule leaves it. A row with K_rr = 0 moves nothing and is
    /// left out of the fit, keeping its target; the remaining rows are fitted by the same rule, and a set left with no row is dropped.
    /// Returns whether it ran a direction solve, whether or not the targets changed: the face's own solve must then be redone.</summary>
    private bool FitRedundantTargets()
    {
        var dependents = ConflictingDependents();
        if (dependents < 0) return false;
        var sets = EqualitySets(dependents);
        sets = WithoutImmobileRows(sets);
        if (sets == 0) return true;
        ApplyFit(sets);
        return true;
    }

    /// <summary>The dependent equality rows of the face into <see cref="_fitDependent"/>: their count when any of their targets
    /// conflicts with the kept rows' (its model slack beyond the slack tolerance), −1 otherwise.</summary>
    private int ConflictingDependents()
    {
        var dependents = 0;
        var conflict = false;
        Grow(ref _fitDependent, Math.Max(1, _m));
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (!_dep[r] || OneSided(r)) continue;
            _fitDependent[dependents++] = r;
            conflict |= MathF.Abs(_rho[r]) > ViolationTolerance * (1f + MathF.Abs(RowTarget[r])) + 8f * Epsilon * _rhoMag[r];
        }
        return conflict ? dependents : -1;
    }

    /// <summary>One row of A per dependent row whose dependency runs through equality rows only (J_p − Σ c_i J_i = 0), into
    /// <see cref="_fitA"/>; returns how many.</summary>
    private int EqualitySets(int dependents)
    {
        Grow(ref _fitA, dependents * RowCount);
        Array.Clear(_fitA, 0, dependents * RowCount);
        var sets = 0;
        for (var d = 0; d < dependents; d++)
        {
            var p = _fitDependent[d];
            // J_p = Σ c_i J_i over the kept rows: the direction solve's multipliers are −c_i.
            SolveWith(Rhs.Direction, p);
            var largest = 0f;
            for (var i = 0; i < _m; i++) if (!_dep[_rows[i]]) largest = MathF.Max(largest, MathF.Abs(_xl[_rows[i]]));
            if (!ThroughEqualitiesOnly(largest)) continue;
            var at = sets++ * RowCount;
            _fitA[at + p] = 1f;
            for (var i = 0; i < _m; i++)
            {
                var r = _rows[i];
                if (!_dep[r] && MathF.Abs(_xl[r]) > 1e-6f * largest) _fitA[at + r] = _xl[r];
            }
        }
        return sets;
    }

    /// <summary>Whether every kept row the last direction solve weights (beyond 10⁻⁶ of its largest coefficient) is an equality row.</summary>
    private bool ThroughEqualitiesOnly(float largest)
    {
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (!_dep[r] && MathF.Abs(_xl[r]) > 1e-6f * largest && OneSided(r)) return false;
        }
        return true;
    }

    /// <summary>Marks the rows the fit moves (<see cref="_fitK"/>[r] = K_rr &gt; 0, and <see cref="RowFitted"/>): a row with K_rr = 0
    /// leaves every set, and a set left with no row is dropped. Returns the sets kept, compacted to the front of <see cref="_fitA"/>.</summary>
    private int WithoutImmobileRows(int sets)
    {
        Grow(ref _fitK, RowCount); Grow(ref _fitTarget, RowCount);
        for (var r = 0; r < RowCount; r++)
        {
            _fitK[r] = 0f;
            var inSet = false;
            for (var d = 0; d < sets && !inSet; d++) inSet = _fitA[d * RowCount + r] != 0f;
            if (!inSet) continue;
            var mobility = Mobility(r);
            if (mobility > 0f) { _fitK[r] = mobility; RowFitted[r] = true; continue; }
            for (var d = 0; d < sets; d++) _fitA[d * RowCount + r] = 0f;
        }
        var kept = 0;
        for (var d = 0; d < sets; d++)
        {
            var any = false;
            for (var r = 0; r < RowCount && !any; r++) any = _fitA[d * RowCount + r] != 0f;
            if (!any) continue;
            if (kept != d) Array.Copy(_fitA, d * RowCount, _fitA, kept * RowCount, RowCount);
            kept++;
        }
        return kept;
    }

    /// <summary>The fit itself over <paramref name="sets"/> sets: t̂ = t − K Aᵀ (A K Aᵀ)⁻¹ A t over the moved rows, scaled as a whole
    /// into their caps.</summary>
    private void ApplyFit(int sets)
    {
        Grow(ref _fitNormal, sets * sets); Grow(ref _fitY, sets);
        for (var a = 0; a < sets; a++)
        {
            var rhs = 0f;
            for (var r = 0; r < RowCount; r++) if (_fitK[r] > 0f) rhs += _fitA[a * RowCount + r] * RowTarget[r];
            _fitY[a] = rhs;
            for (var b = 0; b < sets; b++)
            {
                var s = 0f;
                for (var r = 0; r < RowCount; r++) if (_fitK[r] > 0f) s += _fitA[a * RowCount + r] * _fitK[r] * _fitA[b * RowCount + r];
                _fitNormal[a * sets + b] = s;
            }
        }
        SolveDense(_fitNormal, _fitY, sets);
        var scale = 1f;
        for (var r = 0; r < RowCount; r++)
        {
            if (!(_fitK[r] > 0f)) continue;
            var t = RowTarget[r];
            for (var d = 0; d < sets; d++) t -= _fitK[r] * _fitA[d * RowCount + r] * _fitY[d];
            _fitTarget[r] = t;
            if (MathF.Abs(t) > RowCap[r]) scale = MathF.Min(scale, RowCap[r] / MathF.Abs(t));
        }
        for (var r = 0; r < RowCount; r++) if (_fitK[r] > 0f) RowTarget[r] = scale * _fitTarget[r];
    }

    /// <summary>Gaussian elimination with partial pivoting of the n × n system in place (the solution replaces the right-hand side). The
    /// fit's system A K Aᵀ is positive definite: each set holds its own dependent row, with K_rr &gt; 0. A zero pivot from rounding gives
    /// a non-finite target, which the solve's finiteness check discards with the pass.</summary>
    private static void SolveDense(float[] matrix, float[] rhs, int n)
    {
        for (var k = 0; k < n; k++)
        {
            var pivot = k;
            for (var i = k + 1; i < n; i++) if (MathF.Abs(matrix[i * n + k]) > MathF.Abs(matrix[pivot * n + k])) pivot = i;
            if (pivot != k)
            {
                for (var j = 0; j < n; j++) (matrix[k * n + j], matrix[pivot * n + j]) = (matrix[pivot * n + j], matrix[k * n + j]);
                (rhs[k], rhs[pivot]) = (rhs[pivot], rhs[k]);
            }
            for (var i = k + 1; i < n; i++)
            {
                var l = matrix[i * n + k] / matrix[k * n + k];
                for (var j = k; j < n; j++) matrix[i * n + j] -= l * matrix[k * n + j];
                rhs[i] -= l * rhs[k];
            }
        }
        for (var k = n - 1; k >= 0; k--)
        {
            var v = rhs[k];
            for (var j = k + 1; j < n; j++) v -= matrix[k * n + j] * rhs[j];
            rhs[k] = v / matrix[k * n + k];
        }
    }

    private bool PrepareSolve()
    {
        var nb = BodyCount * Dof;
        _generation++;
        Grow(ref _orderKey, BodyCount);
        ComputeOrder();
        var changed = _nbPrev != BodyCount;
        for (var k = 0; k < BodyCount; k++) { changed |= _orderKey[k] != _order[k]; _orderKey[k] = _order[k]; }
        _orderChanged |= changed;
        Grow(ref _set, RowCount); Grow(ref _inert, RowCount); Grow(ref _noSet, RowCount); Grow(ref _bstate, RowCount);
        Grow(ref _beside, RowCount);
        Array.Clear(_noSet, 0, RowCount); Array.Clear(_beside, 0, RowCount);
        Grow(ref _v, nb); Grow(ref _lam, RowCount); Grow(ref _lamTol, RowCount);
        _boxCount = 0;
        for (var r = 0; r < RowCount; r++)
        {
            if (IsBox(r))
            {
                // A saved side whose bound is not finite (a one-sided box row whose open side flipped since it was saved, such as a
                // capture whose target rate changed sign) enters free: a row held at an infinite bound has no finite impulse.
                var side = RowState[r];
                if (side != BoxSide.Free && !float.IsFinite(side == BoxSide.Upper ? RowHi[r] : RowLo[r])) side = BoxSide.Free;
                _boxCount++; _bstate[r] = side; _set[r] = side == BoxSide.Free;
            }
            else { _bstate[r] = BoxSide.Free; _set[r] = !IsUnilateral(r) || RowActive[r]; }
            var k = Mobility(r);
            _lamTol[r] = k > 0f ? LambdaVelocityTolerance / k : 0f;
        }
        BoxMomentum(_set.AsSpan(0, RowCount));
        // A box row is two complementary one-sided conditions, so it counts twice in the work cap.
        _cap = 4 * (RowCount + _boxCount) + 32;
        for (var i = 0; i < nb; i++) if (!float.IsFinite(Momentum[i]) || !(BodyMass[i] > 0f)) return false;
        for (var e = 0; e < EntryCount * Dof; e++) if (!float.IsFinite(EntryJ[e])) return false;
        for (var r = 0; r < RowCount; r++) if (!float.IsFinite(RowTarget[r])) return false;
        return true;
    }

    /// <summary>Phase 1: a feasible working set. Violated one-sided rows join (a box row past its breakpoint rejoins free); an
    /// inconsistent dependent member is resolved first (a box member saturates on the side of its model slack; a unilateral member
    /// releases the least-index kept row that carries it, by the partial-step ratio rule).</summary>
    private Step PhaseOne(Span<bool> set)
    {
        while (true)
        {
            var p = InconsistentDependent();
            if (p < 0)
            {
                if (JoinViolated(set) == 0) return Step.Done;
            }
            else if (IsBox(p))
            {
                set[p] = false; _bstate[p] = _rho[p] > 0f ? BoxSide.Lower : BoxSide.Upper;
                BoxMomentum(set);
            }
            else if (!ReleaseForDependent(set, p)) { _stalled = true; return Step.Stopped; }
            if (!_history.Add(Hash(set))) { _stalled = true; return Step.Stopped; }
            if (OverCap()) return Step.Stopped;
            if (!Build(set)) return Step.Failed;
            SolveWith(Rhs.Full);
            if (!Finite()) return Step.Failed;
        }
    }

    private int JoinViolated(Span<bool> set)
    {
        PruneDependent(set);
        var added = 0;
        var boxJoined = false;
        for (var r = 0; r < RowCount; r++)
        {
            if (set[r] || !OneSided(r)) continue;
            if (Slack(r, _xv) >= -SlackTol(r, _xv)) continue;
            set[r] = true; added++;
            if (IsBox(r)) { _bstate[r] = BoxSide.Free; boxJoined = true; }
        }
        if (boxJoined) BoxMomentum(set);
        return added;
    }

    /// <summary>Goldfarb–Idnani's partial-step ratio rule: making p hold its target moves the face multipliers along λ_i − θ c_i
    /// (J_p = Σ c_i J_i); the first member to unload (least λ_i / c_i over c_i &gt; 0, a box row reaching a bound) leaves.</summary>
    private bool ReleaseForDependent(Span<bool> set, int p)
    {
        Grow(ref _lamFace, RowCount);
        Array.Copy(_xl, _lamFace, RowCount);
        SolveWith(Rhs.Direction, p);
        var cmax = 0f;
        for (var i = 0; i < _m; i++) if (!_dep[_rows[i]]) cmax = MathF.Max(cmax, MathF.Abs(_xl[_rows[i]]));
        var release = -1; var ratioBest = float.PositiveInfinity; var releaseSide = BoxSide.Free;
        for (var r = 0; r < RowCount; r++)
        {
            if (!set[r] || !OneSided(r) || _dep[r]) continue;
            var c = -_xl[r];
            float ratio; BoxSide side;
            if (IsBox(r))
            {
                if (c > 1e-6f * cmax) { ratio = (_lamFace[r] - RowLo[r]) / c; side = BoxSide.Lower; }
                else if (c < -1e-6f * cmax) { ratio = (_lamFace[r] - RowHi[r]) / c; side = BoxSide.Upper; }
                else continue;
            }
            else
            {
                if (!(c > 1e-6f * cmax)) continue;
                ratio = _lamFace[r] / c; side = BoxSide.Free;
            }
            if (ratio < ratioBest) { release = r; ratioBest = ratio; releaseSide = side; }
        }
        // The direction solve overwrote x: restore the current face minimiser (the factor still holds the set).
        SolveWith(Rhs.Full);
        if (release < 0) return false;
        set[release] = false;
        if (IsBox(release)) { _bstate[release] = releaseSide; BoxMomentum(set); }
        return true;
    }

    /// <summary>Phase 2: primal descent. At each feasible face minimiser the least-index member whose multiplier lies outside its
    /// bound is released (Bland) along one unit-target solve until a row blocks.</summary>
    private Step PhaseTwo(Span<bool> set)
    {
        SettleOnFace(set, true);
        while (true)
        {
            if (!_history2.Add(Hash(set))) { _stalled = true; return Step.Stopped; }
            var (q, sign, bound) = ReleaseCandidate(set);
            while (q < 0)
            {
                if (!_swapped || SwapsBalance(set)) return Step.Done;
                if (!Build(set) || !SolveFace(set, _vIsFaceSolve)) return Step.Failed;
                (q, sign, bound) = ReleaseCandidate(set);
            }
            if (Swap(set, q, sign))
            {
                if (OverCap()) return Step.Stopped;
                TakeMultipliers();
                continue;
            }
            var release = Release(set, q, sign, _xl[q] - bound);
            if (release != Step.Done) return release;
            if (!SolveFace(set, !_carried || IsBox(q))) return Step.Failed;
        }
    }

    /// <summary>Solves the face of the set and settles on it; false when the answer is not finite.</summary>
    private bool SolveFace(Span<bool> set, bool moves)
    {
        SolveWith(Rhs.Full);
        if (!Finite()) return false;
        SettleOnFace(set, moves);
        return true;
    }

    /// <summary>Takes the kept rows and the multipliers of the face solved last. The bodies take its velocities too when
    /// <paramref name="moves"/>; otherwise they stay as they are.</summary>
    private void SettleOnFace(Span<bool> set, bool moves)
    {
        TakeKeptRows(set, _xv);
        _vIsFaceSolve = moves;
        if (moves) Array.Copy(_xv, _v, BodyCount * Dof);
        TakeMultipliers();
    }

    private (int Row, float Sign, float Bound) ReleaseCandidate(ReadOnlySpan<bool> set)
    {
        for (var r = 0; r < RowCount; r++)
        {
            if (!set[r]) continue;
            if (IsUnilateral(r)) { if (_xl[r] < -LamTol(r)) return (r, 1f, 0f); }
            else if (IsBox(r))
            {
                if (_xl[r] > RowHi[r] + LamTol(r)) return (r, -1f, RowHi[r]);
                if (_xl[r] < RowLo[r] - LamTol(r)) return (r, 1f, RowLo[r]);
            }
        }
        return (-1, 0f, 0f);
    }

    /// <summary>The parametric release of q: q's target moves by sign·τ until its multiplier reaches its bound (q leaves) or a
    /// one-sided row blocks. A blocker the kept rows span replaces q by a swap, or cannot carry q's load and does not count; an
    /// independent one joins the face.</summary>
    private Step Release(Span<bool> set, int q, float sign, float pull)
    {
        var nb = BodyCount * Dof;
        Array.Clear(_inert, 0, RowCount);
        _carried = false;
        var rate = 0f;
        for (var turned = true; ;)
        {
            if (turned)
            {
                OpenBeside(set, q);
                UnitTargets(q);
                SolveWith(Rhs.Unit);
                rate = UnitRate();
                if (!(rate > 0f)) { _carried = true; break; }
            }
            var (block, tb) = Blocker(set, -sign * pull / rate, sign);
            for (var i = 0; i < nb; i++) _v[i] += sign * tb * _xv[i];
            if (block < 0) break;
            pull += sign * tb * rate;
            var slot = Slot(block);
            var carries = slot >= 0 && Carries(slot, q) != 0;
            if (carries && IsExact(slot, q)) { Exchange(set, slot, q, sign); return Step.Done; }
            turned = slot < 0;
            if (!turned && !carries) { _inert[block] = true; _beside[block] = IsUnilateral(block); continue; }
            turned = true;
            var joined = Join(set, block, carries, q, sign);
            if (joined != Step.Blocked) return joined;
        }
        Leave(set, q, sign);
        if (OverCap()) return Step.Stopped;
        return Build(set) ? Step.Done : Step.Failed;
    }

    /// <summary>The blocker joins the face through a new factor. Done when q has left with it; Blocked when q's release goes on from the
    /// new factor. A blocker that carries q's load, or that the new factor finds redundant, is tried in q's place.</summary>
    private Step Join(Span<bool> set, int block, bool carries, int q, float sign)
    {
        var (rank, side) = (_kept, _bstate[block]);
        set[block] = true;
        if (IsBox(block)) { _bstate[block] = BoxSide.Free; BoxMomentum(set); }
        if (carries) return Replace(set, block, side, q, sign, rank);
        if (OverCap()) return Step.Stopped;
        if (!Build(set)) return Step.Failed;
        if (_kept <= rank) return Replace(set, block, side, q, sign, rank);
        TakeKeptRows(set, _v);
        if (!_dep[q]) return Step.Blocked;
        Leave(set, q, sign);
        return Step.Done;
    }

    /// <summary>A new factor decides whether <paramref name="block"/>, redundant beside the kept rows, takes q's place: it does when
    /// the rank stays without q. Otherwise it cannot carry q's load: both rows go back, and it does not count in this release.</summary>
    private Step Replace(Span<bool> set, int block, BoxSide side, int q, float sign, int rank)
    {
        Leave(set, q, sign);
        if (OverCap()) return Step.Stopped;
        if (!Build(set)) return Step.Failed;
        if (_kept == rank) return Step.Done;
        set[block] = false; set[q] = true; _inert[block] = true;
        if (IsBox(block)) _bstate[block] = side;
        if (IsBox(q)) _bstate[q] = BoxSide.Free;
        if (IsBox(block) || IsBox(q)) BoxMomentum(set);
        return Build(set) ? Step.Blocked : Step.Failed;
    }

    /// <summary>The work cap: factorisations, and the rows a swap passes or rewrites, <see cref="RowCount"/> of which count as one
    /// factorisation.</summary>
    private bool OverCap() => _capped = Factorisations + _rowPasses / Math.Max(1, RowCount) > _cap;

    private (int Block, float Tau) Blocker(ReadOnlySpan<bool> set, float tauMax, float sign)
    {
        var tb = tauMax; var block = -1;
        for (var r = 0; r < RowCount; r++)
        {
            if (set[r] || !OneSided(r) || _inert[r] || _beside[r]) continue;
            var jz = sign * (IsBox(r) && _bstate[r] == BoxSide.Upper ? -1f : 1f) * RowVelocity(r, _xv);
            if (!(jz < -(8f * Epsilon + RoundingTolerance) * RowVelocityScale(r, _xv))) continue;
            var sl = Slack(r, _v);
            var t = sl <= 0f ? 0f : sl / -jz;
            if (t < tb) { tb = t; block = r; }
        }
        return (block, tb);
    }

    private void Leave(Span<bool> set, int q, float sign)
    {
        set[q] = false;
        if (IsBox(q)) { _bstate[q] = sign < 0f ? BoxSide.Upper : BoxSide.Lower; BoxMomentum(set); }
    }

    /// <summary>The final face: every touching unilateral row joins. When the kept rows span them all, the face minimiser stands and no
    /// new factor is built; otherwise the rank decision picks the basis, and the face is solved again until none joins. A dependent
    /// member with an inconsistent target returns the certified face minimiser whole instead.</summary>
    private Step FinalFace(Span<bool> set)
    {
        var nb = BodyCount * Dof;
        Grow(ref _setCertified, RowCount); Grow(ref _vCertified, nb);
        set.CopyTo(_setCertified);
        Array.Copy(_v, _vCertified, nb);
        while (true)
        {
            // Touching rows the kept rows already span hold with them: they join without changing the face. A violated one does not.
            var touching = 0;
            var spanned = _vIsFaceSolve;
            for (var r = 0; r < RowCount; r++)
            {
                if (set[r] || !IsUnilateral(r) || Slack(r, _v) > SlackTol(r, _v)) continue;
                set[r] = true;
                spanned = spanned && Touches(r, _v) && (_beside[r] || _dep[r] || Eliminate(r));
                touching++;
            }
            if (touching == 0 || spanned) return Step.Done;
            if (!Build(set)) return Step.Failed;
            SolveWith(Rhs.Full);
            if (!Finite()) return Step.Failed;
            if (InconsistentDependent() >= 0)
            {
                _setCertified.AsSpan(0, RowCount).CopyTo(set);
                Array.Copy(_vCertified, _v, nb);
                return Step.Done;
            }
            Array.Copy(_xv, _v, nb);
            _vIsFaceSolve = true;
        }
    }

    /// <summary>The stop rule (Solver Annex, Terms): the stopped solve's iterate, its working set included, is discarded, and the same
    /// rows with the same targets and bounds are finished by <see cref="StopSweeps"/> projected sweeps in row order from λ = 0 and
    /// v = v* (no exact row carries a warm impulse), each row update <see cref="IslandKernel.ProjectRow"/>. Every update is the exact
    /// minimiser of the solve's dual objective along its row, so the kinetic energy less the rows' target work never rises above
    /// v*'s; velocity and multipliers stay paired, momentum is kept, and each row's activity and bound side are read from its
    /// impulse.</summary>
    private void StopRule()
    {
        var nb = BodyCount * Dof;
        Grow(ref _stopMobility, RowCount);
        for (var i = 0; i < nb; i++) _v[i] = Momentum[i] / BodyMass[i];
        for (var r = 0; r < RowCount; r++)
        {
            _lam[r] = 0f;
            _stopMobility[r] = Mobility(r);
        }
        for (var sweep = 0; sweep < StopSweeps; sweep++)
            for (var r = 0; r < RowCount; r++)
            {
                if (!(_stopMobility[r] > 0f)) continue;
                var (lo, hi) = RowKind[r] switch
                {
                    ExactRowKind.Box => (RowLo[r], RowHi[r]),
                    ExactRowKind.Unilateral => (0f, float.PositiveInfinity),
                    _ => (float.NegativeInfinity, float.PositiveInfinity),
                };
                var next = IslandKernel.ProjectRow(_lam[r], RowVelocity(r, _v) - RowTarget[r], _stopMobility[r], lo, hi);
                var delta = next - _lam[r];
                if (delta == 0f) continue;
                _lam[r] = next;
                for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                    for (var k = 0; k < Dof; k++)
                    {
                        var i = EntryBody[e] * Dof + k;
                        _v[i] += EntryJ[e * Dof + k] * delta / BodyMass[i];
                    }
            }
        var set = _set.AsSpan(0, RowCount);
        for (var r = 0; r < RowCount; r++)
        {
            if (IsBox(r))
            {
                _bstate[r] = _lam[r] >= RowHi[r] ? BoxSide.Upper : _lam[r] <= RowLo[r] ? BoxSide.Lower : BoxSide.Free;
                set[r] = _bstate[r] == BoxSide.Free;
            }
            else set[r] = !IsUnilateral(r) || _lam[r] > 0f;
        }
    }

    private void WriteOutput(ReadOnlySpan<bool> set)
    {
        Array.Copy(_v, Velocity, BodyCount * Dof);
        for (var r = 0; r < RowCount; r++)
        {
            if (IsBox(r)) RowState[r] = set[r] ? BoxSide.Free : _bstate[r];
            RowActive[r] = set[r];
            Lambda[r] = CommittedLambda(r);
        }
    }
}
