using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>L6's exact solve (Physics Core §8, Solver Annex, method steps 1 and 3): the velocity nearest the start velocity in the mass
/// norm that meets every exact row of one view, and the impulses that give it. It is a multiplier method. A <em>centre</em> holds one
/// impulse per row; around it each row pulls towards its target like a very stiff spring that stops at the row's bound, and the
/// velocity of least energy under those springs is found by Newton steps, each one sparse Cholesky factor (<see cref="BlockFactor"/>)
/// of the bodies' masses plus the rows between their bounds. The springs' impulses are the next centre. The centres converge to the
/// exact impulses, so the stiffness sets how fast the solve converges and never what it converges to; the velocity returned is always
/// the start velocity plus the returned impulses. All rows change side at once in a Newton step, and only the fronts that a changed
/// row reaches are built again.</summary>
internal sealed class ExactRowSolver
{
    /// <summary>The projected sweeps of the stop rule (Solver Annex, stop rule).</summary>
    public const int StopSweeps = 2;
    /// <summary>A row's spring, relative to its own mobility.</summary>
    private const float Stiffness = 3e3f;
    /// <summary>In m/s, or rad/s for a row that turns: a row is met within this, plus <see cref="RoundingTolerance"/> of the speeds that
    /// form it. Rows that hold one body twice over and disagree by about this much load each other by up to <see cref="Stiffness"/> times
    /// it, 3 mm/s in a substep, and friction acts on that false load (Physics Core §8, Solver Annex, termination).</summary>
    private const float ResidualTolerance = 1e-5f;
    private const float RoundingTolerance = 1f / (1 << 20);
    /// <summary>In m/s or rad/s: met rows whose misses are this small agree. A larger miss that a move of the centre does not shrink is
    /// a disagreement, which loads the bodies by <see cref="Stiffness"/> times itself at every move.</summary>
    private const float Agreement = 1e-7f;
    /// <summary>Targets conflict when a move of the centre leaves every miss within this share of the largest.</summary>
    private const float ConflictShare = 1f / 128f;
    /// <summary>Newton steps and moves of the centre before the stop rule ends the solve.</summary>
    private const int TurnLimit = 160;
    /// <summary>The numbers of a body or a row entry in the solve's own vectors: six dofs and two lanes of padding.</summary>
    private const int Dof = BlockFactor.Dof, Stride = BlockFactor.Stride;

    // ---- input --------------------------------------------------------------------------------------------------------------
    public int BodyCount, RowCount;
    /// <summary>[6·b + k]: the diagonal of M in body dofs (mass three times, then the principal moments).</summary>
    public float[] BodyMass = [];
    /// <summary>[6·b + k]: v*, the velocity the solve starts from.</summary>
    public float[] Start = [];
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
    /// <summary>[6·b + k]: v − v*, exactly 0 where no row acts.</summary>
    public float[] Change = [];
    /// <summary>The first centre on entry (zero after <see cref="Begin"/>) and the impulses on exit.</summary>
    public float[] Lambda = [];
    /// <summary>The equality rows whose targets could not all hold and were replaced by their least-squares fit.</summary>
    public bool[] RowFitted = [];
    /// <summary>Of the last solve: the factors built from the ground, and how often a row changed side between two factors.</summary>
    public int FullFactors { get; private set; }
    public int SideChanges { get; private set; }

    private readonly BlockFactor _factor = new();
    private readonly BlockFactor.RowAdder _addRows;
    /// <summary>The solve's own vectors over bodies: x = M^½ (v − v*), the energy's fall, the Newton step, and M^−½. Only the change of
    /// velocity is solved for, so a small change of a fast or heavy body is not lost in the rounding of its speed.</summary>
    private float[] _x = [], _fall = [], _move = [], _unroot = [];
    /// <summary>Each row's Jacobian over M^½, scaled to length 1, and the terms scaled to match, the target less the row's speed at the
    /// start; and the size of the speeds that difference was formed from, in m/s or rad/s.</summary>
    private float[] _j = [], _length = [], _target = [], _lo = [], _hi = [], _speeds = [];
    /// <summary>Per row: the centre's impulse, J·x − target, the spring's impulse before and after its bound, J·move, and how far the
    /// row was from being met at the last centre.</summary>
    private float[] _centre = [], _miss = [], _pull = [], _impulse = [], _along = [], _gap = [];
    /// <summary>Per row, all bits set or none: between its bounds now, and in the factor.</summary>
    private int[] _between = [], _inFactor = [];
    private int[] _frontOfRow = [], _rowOfFront = [], _nextRow = [], _slot = [], _graphStart = [], _graphBody = [];
    private float[] _factorJ = [];
    private int _graphBodies = -1, _graphRows = -1, _paddedRows;
    private bool _hasFactor, _hasRows;

    public ExactRowSolver() => _addRows = AddRows;

    /// <summary>Opens a new set of rows. Without it, a further <see cref="Solve"/> takes the same rows from the <see cref="Start"/> and
    /// <see cref="RowTarget"/> given then, and from the impulses and sides the last one ended with.</summary>
    public void Begin(int bodies, int rows)
    {
        BodyCount = bodies; RowCount = rows; _hasRows = false;
        Grow(ref BodyMass, bodies * Dof); Grow(ref Start, bodies * Dof); Grow(ref Change, bodies * Dof);
        Grow(ref RowStart, rows + 1); Grow(ref RowTarget, rows); Grow(ref RowKind, rows); Grow(ref RowActive, rows);
        Grow(ref Lambda, rows); Grow(ref RowLo, rows); Grow(ref RowHi, rows); Grow(ref RowState, rows);
        Grow(ref RowCap, rows); Grow(ref RowFitted, rows);
        EntryCount = 0;
        Array.Clear(RowKind, 0, rows); Array.Clear(RowState, 0, rows);
        Array.Clear(RowActive, 0, rows); Array.Clear(RowFitted, 0, rows); Array.Clear(Lambda, 0, rows);
        Array.Fill(RowCap, float.PositiveInfinity, 0, rows);
    }

    public void BeginRow(int r) => RowStart[r] = EntryCount;

    /// <summary>Appends an entry for <paramref name="body"/> to the open row; returns its six Jacobian terms, zeroed.</summary>
    public Span<float> AddEntry(int body)
    {
        var e = EntryCount++;
        GrowKeep(ref EntryBody, EntryCount); GrowKeep(ref EntryJ, EntryCount * Dof);
        EntryBody[e] = body;
        var terms = EntryJ.AsSpan(e * Dof, Dof);
        terms.Clear();
        return terms;
    }

    public void EndRows() => RowStart[RowCount] = EntryCount;

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }
    private static void GrowKeep<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    public ExactSolveEnd Solve()
    {
        FullFactors = 0; SideChanges = 0;
        if (!_hasRows)
        {
            if (!LoadRows()) return ExactSolveEnd.NonFinite;
            ReadGraph();
            _hasRows = true;
        }
        if (!LoadStart()) return ExactSolveEnd.NonFinite;
        StartFromWarmSides();
        var end = Iterate();
        PairWithCentre();
        if (!Finite()) return ExactSolveEnd.NonFinite;
        if (end == ExactSolveEnd.Converged && !Certified()) end = ExactSolveEnd.CertificateStop;
        if (end != ExactSolveEnd.Converged) StopRule();
        WriteOutput();
        return end;
    }

    // ------------------------------------------------------------------ rows
    private bool LoadRows()
    {
        int n = BodyCount * Stride, rows = _paddedRows = RowCount + 3 & ~3;
        Grow(ref _x, n); Grow(ref _fall, n); Grow(ref _move, n); Grow(ref _unroot, n);
        Grow(ref _j, EntryCount * Stride); Grow(ref _length, rows); Grow(ref _target, rows); Grow(ref _lo, rows); Grow(ref _hi, rows);
        Grow(ref _centre, rows); Grow(ref _miss, rows); Grow(ref _pull, rows); Grow(ref _impulse, rows); Grow(ref _along, rows);
        Grow(ref _gap, rows); Grow(ref _between, rows); Grow(ref _speeds, rows);
        Array.Clear(_unroot, 0, n);
        for (var b = 0; b < BodyCount; b++)
            for (var k = 0; k < Dof; k++)
            {
                var mass = BodyMass[b * Dof + k];
                if (!(mass > 0f)) return false;
                _unroot[b * Stride + k] = 1f / MathF.Sqrt(mass);
            }
        for (var r = 0; r < RowCount; r++) if (!LoadRow(r)) return false;
        for (var r = RowCount; r < rows; r++) _length[r] = _target[r] = _lo[r] = _hi[r] = _centre[r] = _miss[r] = _impulse[r] = _along[r] = 0f;
        return true;
    }

    private bool LoadStart()
    {
        var sum = 0f;
        for (var i = 0; i < BodyCount * Dof; i++) sum += Start[i] * 0f;
        for (var r = 0; r < RowCount; r++)
        {
            float speed = 0f, speeds = MathF.Abs(RowTarget[r]);
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            {
                ref var j = ref EntryJ[e * Dof]; ref var v = ref Start[EntryBody[e] * Dof];
                var linear = Vector128.LoadUnsafe(ref j) * Vector128.LoadUnsafe(ref v);
                var angular = (Vector64.LoadUnsafe(ref j, 4) * Vector64.LoadUnsafe(ref v, 4)).ToVector128();
                speed += Vector128.Sum(linear + angular);
                speeds += Vector128.Sum(Vector128.Abs(linear) + Vector128.Abs(angular));
            }
            _target[r] = _length[r] > 0f ? (RowTarget[r] - speed) / _length[r] : 0f;
            _speeds[r] = speeds;
            RowFitted[r] = false;
            sum += RowTarget[r] * 0f;
        }
        // 0 · x is 0 for every finite x and not a number for every other.
        return sum == 0f;
    }

    private bool LoadRow(int r)
    {
        int first = RowStart[r], end = RowStart[r + 1];
        var sum = 0f;
        for (var e = first; e < end; e++)
        {
            ref var from = ref EntryJ[e * Dof]; ref var unroot = ref _unroot[EntryBody[e] * Stride];
            var a = Vector128.LoadUnsafe(ref from) * Vector128.LoadUnsafe(ref unroot);
            var b = Vector64.LoadUnsafe(ref from, 4).ToVector128() * Vector128.LoadUnsafe(ref unroot, 4);
            a.StoreUnsafe(ref _j[e * Stride]); b.StoreUnsafe(ref _j[e * Stride], 4);
            sum += Vector128.Sum(a * a + b * b);
        }
        var length = _length[r] = MathF.Sqrt(sum);
        if (!float.IsFinite(length)) return false;
        // A row that no body can move takes no impulse.
        var inverse = length > 0f ? 1f / length : 0f;
        for (var i = first * Stride; i < end * Stride; i += 4) (Vector128.LoadUnsafe(ref _j[i]) * inverse).StoreUnsafe(ref _j[i]);
        (_lo[r], _hi[r]) = length > 0f
            ? RowKind[r] switch
            {
                ExactRowKind.Unilateral => (0f, float.PositiveInfinity),
                ExactRowKind.Box => (RowLo[r] * length, RowHi[r] * length),
                _ => (float.NegativeInfinity, float.PositiveInfinity),
            }
            : (0f, 0f);
        return true;
    }

    /// <summary>x += by · row r.</summary>
    private void Push(float[] x, int r, float by)
    {
        int first = RowStart[r], count = RowStart[r + 1] - first;
        var scale = Vector128.Create(by);
        ref var j = ref _j[first * Stride];
        foreach (var body in EntryBody.AsSpan(first, count))
        {
            ref var at = ref x[body * Stride];
            Vector128.MultiplyAddEstimate(Vector128.LoadUnsafe(ref j), scale, Vector128.LoadUnsafe(ref at)).StoreUnsafe(ref at);
            Vector128.MultiplyAddEstimate(Vector128.LoadUnsafe(ref j, 4), scale, Vector128.LoadUnsafe(ref at, 4)).StoreUnsafe(ref at, 4);
            j = ref Unsafe.Add(ref j, Stride);
        }
    }

    /// <summary>Row r · x.</summary>
    private float Along(float[] x, int r)
    {
        int first = RowStart[r], count = RowStart[r + 1] - first;
        var sum = Vector128<float>.Zero;
        ref var j = ref _j[first * Stride];
        foreach (var body in EntryBody.AsSpan(first, count))
        {
            ref var at = ref x[body * Stride];
            sum = Vector128.MultiplyAddEstimate(Vector128.LoadUnsafe(ref at), Vector128.LoadUnsafe(ref j), sum);
            sum = Vector128.MultiplyAddEstimate(Vector128.LoadUnsafe(ref at, 4), Vector128.LoadUnsafe(ref j, 4), sum);
            j = ref Unsafe.Add(ref j, Stride);
        }
        return Vector128.Sum(sum);
    }

    private float Tolerance(int r)
    {
        var sum = Vector128<float>.Zero;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
        {
            ref var at = ref _x[EntryBody[e] * Stride]; ref var j = ref _j[e * Stride];
            sum += Vector128.Abs(Vector128.LoadUnsafe(ref at) * Vector128.LoadUnsafe(ref j)) +
                Vector128.Abs(Vector128.LoadUnsafe(ref at, 4) * Vector128.LoadUnsafe(ref j, 4));
        }
        return ResidualTolerance + RoundingTolerance * (_speeds[r] + Vector128.Sum(sum) * _length[r]);
    }

    /// <summary>An impulse of row r within its bounds.</summary>
    private float Within(int r, float impulse) => MathF.Min(MathF.Max(impulse, _lo[r]), _hi[r]);

    // ------------------------------------------------------------------ the factor
    private void ReadGraph()
    {
        if (_graphBodies == BodyCount && _graphRows == RowCount &&
            RowStart.AsSpan(0, RowCount + 1).SequenceEqual(_graphStart.AsSpan(0, RowCount + 1)) &&
            EntryBody.AsSpan(0, EntryCount).SequenceEqual(_graphBody.AsSpan(0, EntryCount)))
        {
            _hasFactor &= _j.AsSpan(0, EntryCount * Stride).SequenceEqual(_factorJ.AsSpan(0, EntryCount * Stride));
            return;
        }
        _hasFactor = false;
        _graphBodies = BodyCount; _graphRows = RowCount;
        Grow(ref _graphStart, RowCount + 1); Grow(ref _graphBody, EntryCount);
        RowStart.AsSpan(0, RowCount + 1).CopyTo(_graphStart); EntryBody.AsSpan(0, EntryCount).CopyTo(_graphBody);
        _factor.BeginGraph(BodyCount);
        for (var r = 0; r < RowCount; r++)
            for (var a = RowStart[r]; a < RowStart[r + 1]; a++)
                for (var b = a + 1; b < RowStart[r + 1]; b++) _factor.Join(EntryBody[a], EntryBody[b]);
        _factor.EndGraph();
        Grow(ref _frontOfRow, RowCount); Grow(ref _nextRow, RowCount); Grow(ref _rowOfFront, _factor.FrontCount); Grow(ref _slot, EntryCount);
        Grow(ref _inFactor, _paddedRows);
        Array.Fill(_rowOfFront, -1, 0, _factor.FrontCount);
        for (var r = RowCount - 1; r >= 0; r--) PlaceRow(r);
    }

    /// <summary>A row belongs to the front of its first eliminated body, which holds every other body of the row.</summary>
    private void PlaceRow(int r)
    {
        _frontOfRow[r] = 0;
        var first = -1;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            if (first < 0 || _factor.PositionOf(EntryBody[e]) < _factor.PositionOf(first)) first = EntryBody[e];
        if (first < 0) return;
        var front = _frontOfRow[r] = _factor.FrontOf(first);
        _nextRow[r] = _rowOfFront[front]; _rowOfFront[front] = r;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++) _slot[e] = _factor.SlotIn(front, EntryBody[e]) * Dof;
    }

    /// <summary>Brings the factor to the rows that are between their bounds now.</summary>
    private void Factorise()
    {
        var changes = 0;
        for (var r = 0; r < _paddedRows; r += 4)
        {
            var now = Vector128.LoadUnsafe(ref _between[r]);
            if (now == Vector128.LoadUnsafe(ref _inFactor[r])) continue;
            for (var i = r; i < Math.Min(r + 4, RowCount); i++)
            {
                if (_between[i] == _inFactor[i]) continue;
                _factor.Mark(_frontOfRow[i]);
                changes++;
            }
            now.StoreUnsafe(ref _inFactor[r]);
        }
        if (!_hasFactor)
        {
            _factor.MarkAll();
            FullFactors++;
            Grow(ref _factorJ, EntryCount * Stride);
            _j.AsSpan(0, EntryCount * Stride).CopyTo(_factorJ);
            _hasFactor = true;
        }
        else if (changes == 0) return;
        else SideChanges += changes;
        _factor.Factorise(_addRows);
    }

    private void AddRows(int front, Span<float> triangle, int width)
    {
        ref var corner = ref MemoryMarshal.GetReference(triangle);
        for (var r = _rowOfFront[front]; r >= 0; r = _nextRow[r])
        {
            if (_inFactor[r] == 0) continue;
            for (var a = RowStart[r]; a < RowStart[r + 1]; a++)
                for (var b = RowStart[r]; b < RowStart[r + 1]; b++)
                    if (_slot[b] >= _slot[a]) AddProduct(ref Unsafe.Add(ref corner, _slot[a] * width + _slot[b]), ref _j[a * Stride], ref _j[b * Stride], width);
        }
    }

    /// <summary>block += stiffness · a · bᵀ, six by six.</summary>
    private static void AddProduct(ref float block, ref float a, ref float b, int width)
    {
        var low = Vector128.LoadUnsafe(ref b) * Stiffness; var high = Vector64.LoadUnsafe(ref b, 4) * Stiffness;
        for (var q = 0; q < Dof; q++)
        {
            var by = Unsafe.Add(ref a, q);
            Vector128.MultiplyAddEstimate(low, Vector128.Create(by), Vector128.LoadUnsafe(ref block)).StoreUnsafe(ref block);
            Vector64.MultiplyAddEstimate(high, Vector64.Create(by), Vector64.LoadUnsafe(ref block, 4)).StoreUnsafe(ref block, 4);
            block = ref Unsafe.Add(ref block, width);
        }
    }

    private void SolveMove()
    {
        Factorise();
        Array.Copy(_fall, _move, BodyCount * Stride);
        _factor.Solve(_move);
    }

    // ------------------------------------------------------------------ the iteration
    /// <summary>The first velocity: the last solve's sides taken as they were, each row between its bounds pulled both ways. When
    /// the sides still hold it is the first centre's least-energy velocity already.</summary>
    private void StartFromWarmSides()
    {
        var n = BodyCount * Stride;
        Array.Clear(_fall, 0, n); Array.Clear(_between, 0, _paddedRows);
        for (var r = 0; r < RowCount; r++)
        {
            _centre[r] = Within(r, Lambda[r] * _length[r]);
            _miss[r] = -_target[r];
            var (between, held) = WarmSide(r);
            if (between) { _between[r] = -1; held = _centre[r] - Stiffness * _miss[r]; }
            _impulse[r] = held;
            if (held != 0f) Push(_fall, r, held);
        }
        SolveMove();
        Array.Copy(_move, _x, n);
        for (var r = 0; r < RowCount; r++) _miss[r] += Along(_move, r);
    }

    /// <summary>Whether row r starts between its bounds, and otherwise the impulse of the bound it starts at.</summary>
    private (bool Between, float Held) WarmSide(int r)
    {
        if (!(_length[r] > 0f)) return (false, 0f);
        if (RowKind[r] == ExactRowKind.Unilateral) return (RowActive[r], 0f);
        if (RowKind[r] == ExactRowKind.Equality || RowState[r] == BoxSide.Free) return (true, 0f);
        var held = RowState[r] == BoxSide.Upper ? _hi[r] : _lo[r];
        return float.IsFinite(held) ? (false, held) : (true, 0f);
    }

    private static void Add(float[] to, float[] from, float by, int n)
    {
        for (var i = 0; i < n; i += 4) (Vector128.LoadUnsafe(ref to[i]) + Vector128.LoadUnsafe(ref from[i]) * by).StoreUnsafe(ref to[i]);
    }

    private ExactSolveEnd Iterate()
    {
        var conflict = float.PositiveInfinity; var centres = 0; var last = 0f; var unloaded = false;
        var settled = ReadSides();
        for (var turn = 0; turn < TurnLimit; turn++)
        {
            if (!settled && !HasStoppedFalling())
            {
                settled = NewtonStep();
                continue;
            }
            var (worst, largest, still) = MoveCentre();
            var met = worst <= 1f;
            if (met && (unloaded || largest <= Agreement)) return ExactSolveEnd.Converged;
            var stuck = centres++ > 0 && (met ? largest > .5f * last : still);
            last = largest;
            if (stuck)
            {
                // The speeds of a fit carry the rounding of the impulses that pulled at the conflict, which are smaller at each fit;
                // when a fit no longer halves the conflict, what is left is rounding.
                if (!met && largest > .5f * conflict) return ExactSolveEnd.Converged;
                // Met rows may still disagree within the tolerance, and then they load each other more at every move of the centre.
                // One fit takes the disagreement away, and the solve goes on from no load.
                if (met) unloaded = true; else conflict = largest;
                centres = 0;
                FitTargets();
            }
            ReadSides();
            settled = false;
        }
        return ExactSolveEnd.WorkCapStop;
    }

    /// <summary>Reads each row's spring at the present velocity. Returns whether no row changed side by more than its tolerance.</summary>
    private bool ReadSides()
    {
        var stiffness = Vector128.Create(Stiffness); var enough = Vector128.Create(.25f * ResidualTolerance);
        var changed = Vector128<int>.Zero;
        for (var r = 0; r < _paddedRows; r += 4)
        {
            var lo = Vector128.LoadUnsafe(ref _lo[r]); var hi = Vector128.LoadUnsafe(ref _hi[r]);
            var pull = Vector128.LoadUnsafe(ref _centre[r]) - stiffness * Vector128.LoadUnsafe(ref _miss[r]);
            pull.StoreUnsafe(ref _pull[r]);
            var between = (Vector128.GreaterThan(pull, lo) & Vector128.LessThan(pull, hi)).AsInt32();
            var before = Vector128.LoadUnsafe(ref _between[r]);
            var past = Vector128.Min(Vector128.Abs(pull - lo), Vector128.Abs(pull - hi)) * Vector128.LoadUnsafe(ref _length[r]);
            changed |= (between ^ before) & Vector128.GreaterThan(past, enough).AsInt32();
            // A row may also go from one bound straight to the other.
            var impulse = Vector128.Min(Vector128.Max(pull, lo), hi);
            changed |= ~(between | before | Vector128.Equals(impulse, Vector128.LoadUnsafe(ref _impulse[r])).AsInt32());
            impulse.StoreUnsafe(ref _impulse[r]);
            between.StoreUnsafe(ref _between[r]);
        }
        return changed == Vector128<int>.Zero;
    }

    /// <summary>Reads how the energy falls at the present velocity. The next centre moves the velocity by just that, so when it is a
    /// small part of the tolerance the centre may move.</summary>
    private bool HasStoppedFalling()
    {
        var n = BodyCount * Stride;
        for (var i = 0; i < n; i += 4) (-Vector128.LoadUnsafe(ref _x[i])).StoreUnsafe(ref _fall[i]);
        for (var r = 0; r < RowCount; r++) if (_impulse[r] != 0f) Push(_fall, r, _impulse[r]);
        var most = Vector128<float>.Zero;
        for (var i = 0; i < n; i += 4) most = Vector128.Max(most, Vector128.Abs(Vector128.LoadUnsafe(ref _fall[i])) * Vector128.LoadUnsafe(ref _unroot[i]));
        return Vector128.LessThanOrEqualAll(most, Vector128.Create(.25f * ResidualTolerance));
    }

    /// <summary>One Newton step from the present velocity; returns whether it ended on the sides it was taken for.</summary>
    private bool NewtonStep()
    {
        var n = BodyCount * Stride;
        SolveMove();
        Vector128<float> slopes = default, curves = default;
        for (var i = 0; i < n; i += 4)
        {
            var move = Vector128.LoadUnsafe(ref _move[i]);
            slopes -= Vector128.LoadUnsafe(ref _fall[i]) * move; curves += move * move;
        }
        for (var r = 0; r < RowCount; r++) _along[r] = Along(_move, r);
        var step = StepLength(Vector128.Sum(slopes), Vector128.Sum(curves));
        Add(_x, _move, step, n);
        Add(_miss, _along, step, _paddedRows);
        return ReadSides() && step == 1f;
    }

    /// <summary>The whole step when the energy still falls or has stopped falling at its end, otherwise the point on it where it stops
    /// falling, found by false position on the energy's slope, which only grows along the step.</summary>
    private float StepLength(float slope, float curve)
    {
        var enough = -slope / 16f;
        var end = SlopeAt(1f, slope, curve);
        if (!(end > enough)) return 1f;
        float low = 0f, high = 1f, atLow = slope, atHigh = end;
        for (var i = 0; i < 16; i++)
        {
            var a = Math.Clamp(low - atLow * (high - low) / (atHigh - atLow), low + .05f * (high - low), high - .05f * (high - low));
            var at = SlopeAt(a, slope, curve);
            if (MathF.Abs(at) <= enough) return a;
            if (at < 0f) { low = a; atLow = at; } else { high = a; atHigh = at; }
        }
        return low > 0f ? low : high;
    }

    private float SlopeAt(float a, float slope, float curve)
    {
        var sum = Vector128<float>.Zero; var by = Vector128.Create(Stiffness * a);
        for (var r = 0; r < _paddedRows; r += 4)
        {
            var along = Vector128.LoadUnsafe(ref _along[r]);
            var impulse = Vector128.Min(Vector128.Max(Vector128.LoadUnsafe(ref _pull[r]) - by * along, Vector128.LoadUnsafe(ref _lo[r])),
                Vector128.LoadUnsafe(ref _hi[r]));
            sum += (Vector128.LoadUnsafe(ref _impulse[r]) - impulse) * along;
        }
        return slope + a * curve + Vector128.Sum(sum);
    }

    /// <summary>The springs' impulses become the centre and the velocity is made again from them. Returns the largest miss in
    /// tolerances and in m/s or rad/s, and whether the misses stand still although they are not met.</summary>
    private (float Worst, float Largest, bool Still) MoveCentre()
    {
        Array.Copy(_impulse, _centre, _paddedRows);
        PairWithCentre();
        float worst = 0f, largest = 0f, change = 0f;
        for (var r = 0; r < RowCount; r++)
        {
            _miss[r] = Along(_x, r) - _target[r];
            // The impulse that would meet the row alone, within its bounds: as a speed, how far the row is from its law. A row's own
            // mobility is 1 here, so a wrong impulse and a wrong speed count alike, however narrow the bounds are.
            var gap = (Within(r, _centre[r] - _miss[r]) - _centre[r]) * _length[r];
            var size = MathF.Abs(gap);
            if (size > ResidualTolerance) worst = MathF.Max(worst, size / Tolerance(r));
            largest = MathF.Max(largest, size);
            change = MathF.Max(change, MathF.Abs(gap - _gap[r]));
            _gap[r] = gap;
        }
        return (worst, largest, change <= ConflictShare * largest);
    }

    private void PairWithCentre()
    {
        Array.Clear(_x, 0, BodyCount * Stride);
        for (var r = 0; r < RowCount; r++) if (_centre[r] != 0f) Push(_x, r, _centre[r]);
    }

    /// <summary>The rows' targets cannot all hold (Solver Annex, redundant rows): the velocity stands at their least-squares fit
    /// already, each row's miss weighted by its inverse mobility, so each such row takes the speed it has as its target, all of them scaled
    /// together into their caps. The impulses that pulled at the conflict are dropped with the centre.</summary>
    private void FitTargets()
    {
        var scale = 1f;
        for (var r = 0; r < RowCount; r++)
        {
            if (MathF.Abs(_gap[r]) <= Tolerance(r)) continue;
            var fitted = MathF.Abs(RowTarget[r] - _gap[r]);
            RowFitted[r] = RowKind[r] == ExactRowKind.Equality;
            if (fitted > RowCap[r]) scale = MathF.Min(scale, RowCap[r] / fitted);
        }
        for (var r = 0; r < RowCount; r++)
        {
            if (_gap[r] == 0f) continue;
            var by = MathF.Abs(_gap[r]) <= Tolerance(r) ? -_gap[r] : (RowTarget[r] - _gap[r]) * scale - RowTarget[r];
            _target[r] += by / _length[r];
            RowTarget[r] += by;
        }
        Array.Clear(_centre, 0, RowCount); Array.Clear(_x, 0, BodyCount * Stride);
        for (var r = 0; r < RowCount; r++) _miss[r] = -_target[r];
    }

    // ------------------------------------------------------------------ the end of a solve
    private bool Finite()
    {
        for (var i = 0; i < BodyCount * Stride; i++) if (!float.IsFinite(_x[i])) return false;
        for (var r = 0; r < RowCount; r++) if (!float.IsFinite(_centre[r])) return false;
        return true;
    }

    /// <summary>The energy certificate (Solver Annex, stop rule): E(v) ≤ E(v*) + Σ λ_r t_r, which for a velocity made from its impulses
    /// reads Σ λ_r (J_r v − t_r) ≤ E(v − v*). It allows the work of the impulses over the misses that count as met.</summary>
    private bool Certified()
    {
        float moved = 0f, met = 0f, over = 0f;
        for (var i = 0; i < BodyCount * Stride; i++) moved += .5f * _x[i] * _x[i];
        for (var r = 0; r < RowCount; r++)
        {
            if (_centre[r] == 0f) continue;
            over += _centre[r] * _miss[r];
            met += MathF.Abs(_centre[r]) * Tolerance(r) / _length[r];
        }
        return over - moved <= met;
    }

    /// <summary>The stop rule (Solver Annex): projected sweeps in row order from the last centre. No centre and no sweep raises the
    /// solve's dual objective, so the kinetic energy less the rows' target work never passes the start's.</summary>
    private void StopRule()
    {
        for (var sweep = 0; sweep < StopSweeps; sweep++)
            for (var r = 0; r < RowCount; r++)
            {
                if (!(_length[r] > 0f)) continue;
                var next = IslandKernel.ProjectRow(_centre[r], Along(_x, r) - _target[r], 1f, _lo[r], _hi[r]);
                var by = next - _centre[r];
                if (by == 0f) continue;
                _centre[r] = next;
                Push(_x, r, by);
            }
        for (var r = 0; r < RowCount; r++) _miss[r] = Along(_x, r) - _target[r];
    }

    private void WriteOutput()
    {
        for (var b = 0; b < BodyCount; b++)
            for (var k = 0; k < Dof; k++) Change[b * Dof + k] = _x[b * Stride + k] * _unroot[b * Stride + k];
        for (var r = 0; r < RowCount; r++)
        {
            var impulse = _length[r] > 0f ? _centre[r] / _length[r] : 0f;
            if (RowKind[r] == ExactRowKind.Box)
            {
                RowState[r] = _centre[r] >= _hi[r] ? BoxSide.Upper : _centre[r] <= _lo[r] ? BoxSide.Lower : BoxSide.Free;
                // A row at its bound gives the bound itself: scaled to the row's length and back it can lose its last bit, and a reader
                // that asks whether the row reached its bound would be told no.
                impulse = !(_length[r] > 0f) ? 0f : RowState[r] switch
                {
                    BoxSide.Upper => RowHi[r],
                    BoxSide.Lower => RowLo[r],
                    _ => Math.Clamp(impulse, RowLo[r], RowHi[r]),
                };
                RowActive[r] = RowState[r] == BoxSide.Free;
            }
            else RowActive[r] = RowKind[r] == ExactRowKind.Equality || impulse > 0f || _miss[r] * _length[r] <= Tolerance(r);
            Lambda[r] = impulse;
        }
    }
}
