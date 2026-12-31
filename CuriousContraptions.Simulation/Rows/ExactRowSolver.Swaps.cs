namespace CuriousContraptions.Simulation.Rows;

/// <summary>Swaps between redundant rows (Solver Annex, redundant rows). A row in the span of the kept rows can take the place of one
/// of them without changing the held directions, so the factor stays as it is; only the shares of the load change, and the target of a
/// kept row that has left. Both are arithmetic on the row's dependency J_d = Σ c_di J_i, which one pass of the row through the
/// recorded eliminations gives.</summary>
internal sealed partial class ExactRowSolver
{
    /// <summary>Swaps the last solve made, and how often their measured residual made it rebuild the factor.</summary>
    public int Swaps, SwapRebuilds;
    /// <summary>The unilateral rows outside the working set that touch and are known to be redundant: free to take a kept row's
    /// place.</summary>
    private bool[] _beside = [];
    /// <summary>One dependency (RowCount coefficients, over the kept rows of the working set) per redundant row in
    /// <see cref="_tableRow"/>.</summary>
    private float[] _table = [];
    private int[] _tableRow = [];
    private bool[] _inTable = [];
    /// <summary>What each dependency leaves over of its row: at most the rank tolerance of it, and the last eliminated row's.</summary>
    private float[] _leftOver = [];
    private float _eliminatedLeftOver;
    private int _tableRows;
    /// <summary>Rows passed through the eliminations and dependencies rewritten in this solve; they count towards the work cap.</summary>
    private int _rowPasses;
    /// <summary>Whether the table belongs to the current factor, and whether a swap has moved the kept rows off the factor's own
    /// choice. A new factor clears both.</summary>
    private bool _tabled, _swapped;
    private bool[] _frontReached = [];
    private float[] _factorLambda = [], _factorLambdaMag = [], _unitTarget = [], _faceTarget = [], _balance = [], _balanceMag = [], _remainder = [];

    /// <summary>Settles the working set at <paramref name="v"/>: a new factor's redundant unilateral rows leave the set, and the known
    /// redundant rows that touch stay beside it.</summary>
    private void TakeKeptRows(Span<bool> set, ReadOnlySpan<float> v)
    {
        for (var i = 0; !_swapped && i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r] && IsUnilateral(r)) { set[r] = false; _beside[r] = true; }
        }
        for (var r = 0; r < RowCount; r++) if (_beside[r]) _beside[r] = !set[r] && Touches(r, v);
    }

    private bool Touches(int r, ReadOnlySpan<float> v) => MathF.Abs(Slack(r, v)) <= SlackTol(r, v);

    // ---- the table ------------------------------------------------------------------------------------------------------------
    /// <summary>Tables the redundant rows in and beside the set for a new factor, and keeps the factor's multipliers.</summary>
    private void FillTable(ReadOnlySpan<bool> set)
    {
        if (_tabled) return;
        _tabled = true;
        _tableRows = 0;
        Grow(ref _inTable, RowCount); Grow(ref _factorLambda, RowCount); Grow(ref _factorLambdaMag, RowCount);
        Array.Clear(_inTable, 0, RowCount);
        Array.Copy(_xl, _factorLambda, RowCount); Array.Copy(_xlMag, _factorLambdaMag, RowCount);
        for (var r = 0; r < RowCount; r++)
            if (_beside[r] || (set[r] && _dep[r])) _beside[r] = Slot(r) >= 0 && _beside[r];
    }

    /// <summary>The table's place of row <paramref name="r"/>, which is entered if the kept rows span it; −1 when they do not.</summary>
    private int Slot(int r)
    {
        for (var s = 0; _inTable[r] && s < _tableRows; s++) if (_tableRow[s] == r) return s;
        if (!Eliminate(r)) return -1;
        GrowKeep(ref _table, (_tableRows + 1) * RowCount); GrowKeep(ref _tableRow, _tableRows + 1); GrowKeep(ref _leftOver, _tableRows + 1);
        Array.Clear(_table, _tableRows * RowCount, RowCount);
        _leftOver[_tableRows] = _eliminatedLeftOver;
        Unroll(_tableRows * RowCount);
        // Where the factor's kept row has left the set, its own dependency stands for it.
        for (var s = 0; _swapped && s < _tableRows; s++) Substitute(_tableRows, _tableRow[s], s);
        _tableRow[_tableRows] = r; _inTable[r] = true;
        return _tableRows++;
    }

    /// <summary>Passes row r through the factor's eliminations, body by body, with the rank decision a build would take: false when a
    /// remainder beyond <see cref="RankTolerance"/> of its running magnitude is left on an eliminated body. Leaves its multiples of
    /// each front's pivot rows in the fronts' Mu.</summary>
    private bool Eliminate(int r)
    {
        _rowPasses++;
        var n = BodyCount * Dof;
        Grow(ref _remainder, n); Grow(ref _frontReached, BodyCount);
        Array.Clear(_remainder, 0, n); Array.Clear(_frontReached, 0, BodyCount);
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            for (var q = 0; q < Dof; q++) _remainder[EntryBody[e] * Dof + q] += _js[e * Dof + q];
        var scale = _rowRef[r];
        _eliminatedLeftOver = 0f;
        for (var k = 0; k < BodyCount; k++)
        {
            var f = _fronts[k];
            var own = _remainder.AsSpan(f.Body * Dof, Dof);
            var size = Largest(own);
            if (size == 0f) continue;
            // A remainder of rounding is passed over; one between rounding and the rank tolerance is eliminated further.
            if (size <= Epsilon * scale)
            {
                _eliminatedLeftOver = MathF.Max(_eliminatedLeftOver, size);
                continue;
            }
            Reach(k);
            scale = TakePivotRows(f, own, scale);
            size = Largest(own);
            if (size > RankTolerance * scale) return false;
            _eliminatedLeftOver = MathF.Max(_eliminatedLeftOver, size);
        }
        return true;
    }

    /// <summary>Subtracts from the row in elimination the multiples of the front's pivot rows that clear its pivot columns; returns the
    /// row's running magnitude.</summary>
    private float TakePivotRows(Front f, ReadOnlySpan<float> own, float scale)
    {
        for (var pi = 0; pi < f.K; pi++)
        {
            var p = f.PivSlot[pi];
            f.Mu[p] = own[f.HPivCol[p]] / f.H[p * f.Nc + f.HPivCol[p]];
            scale += MathF.Abs(f.Mu[p]) * f.HRef[p];
        }
        for (var pi = 0; pi < f.K; pi++)
        {
            var p = f.PivSlot[pi];
            var l = f.Mu[p];
            if (l == 0f) continue;
            for (var g = 0; g < f.G; g++)
                for (var q = 0; q < Dof; q++) _remainder[f.Bodies[g] * Dof + q] -= l * f.H[p * f.Nc + g * Dof + q];
            _remainder[f.Body * Dof + f.HPivCol[p]] = 0f;
        }
        return scale;
    }

    private static float Largest(ReadOnlySpan<float> values)
    {
        var largest = 0f;
        foreach (var x in values) largest = MathF.Max(largest, MathF.Abs(x));
        return largest;
    }

    private void Reach(int k)
    {
        _frontReached[k] = true;
        Array.Clear(_fronts[k].Mu, 0, _fronts[k].Nh);
    }

    /// <summary>Unrolls the multiples of pivot rows in the fronts' Mu, from the last front to the first, into coefficients of the kept
    /// rows themselves.</summary>
    private void Unroll(int at)
    {
        for (var k = BodyCount - 1; k >= 0; k--)
        {
            if (!_frontReached[k]) continue;
            var f = _fronts[k];
            for (var o = f.NOps - 1; o >= 0; o--) f.Mu[f.OpP[o]] -= f.OpL[o] * f.Mu[f.OpJ[o]];
            for (var i = 0; i < f.Nh; i++)
            {
                if (f.Mu[i] == 0f) continue;
                var src = f.HSrc[i];
                if (src < 0) { _table[at + (-1 - src)] = f.Mu[i]; continue; }
                var child = src >> 16;
                if (!_frontReached[child]) Reach(child);
                _fronts[child].Mu[_fronts[child].HContrib[src & 0xFFFF]] = f.Mu[i];
            }
        }
    }

    /// <summary>In the dependency in <paramref name="slot"/>, row q gives way to its own dependency in <paramref name="by"/>.</summary>
    private void Substitute(int slot, int q, int by)
    {
        int at = slot * RowCount, from = by * RowCount;
        var c = _table[at + q];
        if (c == 0f) return;
        _table[at + q] = 0f;
        for (var r = 0; r < RowCount; r++) _table[at + r] += c * _table[from + r];
        _leftOver[slot] += MathF.Abs(c) * _leftOver[by];
    }

    /// <summary>Whether the row in <paramref name="slot"/> can take q's place by arithmetic: the dependency then gives J_q to rounding.
    /// A row redundant only to the rank tolerance takes q's place in a new factor, which holds its own Jacobian.</summary>
    private bool IsExact(int slot, int q) => _leftOver[slot] <= RoundingTolerance * MathF.Abs(_table[slot * RowCount + q]) * _rowRef[q];

    /// <summary>The sign of c_dq for the row in <paramref name="slot"/>; 0 within the rank tolerance of the dependency's magnitude, where
    /// the row could not take q's place.</summary>
    private int Carries(int slot, int q)
    {
        var at = slot * RowCount;
        var c = _table[at + q];
        if (c == 0f) return 0;
        var scale = 0f;
        for (var r = 0; r < RowCount; r++) scale += MathF.Abs(_table[at + r]) * _rowRef[r];
        return MathF.Abs(c) * _rowRef[q] <= RankTolerance * scale ? 0 : MathF.Sign(c);
    }

    // ---- swaps ----------------------------------------------------------------------------------------------------------------
    /// <summary>Hands the load of kept row <paramref name="q"/>, outside its bound, to a redundant row at once: to one the set already
    /// holds, or to the least-index touching row that opposes q's release. Returns false when there is none; q's release then moves the
    /// bodies.</summary>
    private bool Swap(Span<bool> set, int q, float sign)
    {
        FillTable(set);
        var slot = -1;
        for (var s = 0; s < _tableRows; s++)
        {
            var d = _tableRow[s];
            if (!set[d] && !_beside[d]) continue;
            if (slot >= 0 && !Precedes(set, d, _tableRow[slot])) continue;
            var c = Carries(s, q);
            if (c != 0 && (set[d] || sign * c < 0f) && IsExact(s, q)) slot = s;
        }
        if (slot < 0) return false;
        var boxes = IsBox(q) || IsBox(_tableRow[slot]);
        Exchange(set, slot, q, sign);
        if (boxes) SolveWith(Rhs.Full); else ShareLoad(set);
        return true;
    }

    /// <summary>The order of takers: rows the set holds first, then the least index (Bland).</summary>
    private static bool Precedes(ReadOnlySpan<bool> set, int a, int b) => set[a] == set[b] ? a < b : set[a];

    /// <summary>The row of <paramref name="slot"/> becomes a kept row in place of q, which leaves on its released side: J_q =
    /// (J_d − Σ_{i≠q} c_di J_i) ÷ c_dq takes the slot, and every other dependency on q is rewritten with it.</summary>
    private void Exchange(Span<bool> set, int slot, int q, float sign)
    {
        _rowPasses += _tableRows;
        var at = slot * RowCount;
        var d = _tableRow[slot];
        var pivot = _table[at + q];
        _table[at + q] = 0f;
        for (var r = 0; r < RowCount; r++) _table[at + r] /= -pivot;
        _table[at + d] = 1f / pivot;
        _leftOver[slot] /= MathF.Abs(pivot);
        _tableRow[slot] = q; _inTable[q] = true; _inTable[d] = false;
        for (var s = 0; s < _tableRows; s++) if (s != slot) Substitute(s, q, slot);
        set[d] = true;
        if (IsBox(d)) { _bstate[d] = BoxSide.Free; BoxMomentum(set); }
        Leave(set, q, sign);
        _beside[d] = false; _beside[q] = IsUnilateral(q);
        _swapped = true;
        Swaps++;
    }

    /// <summary>The kept rows' multipliers from the factor's own: a row the factor kept that has left the set hands its load on by its
    /// dependency, always from the factor's multipliers, so rounding does not build up from swap to swap.</summary>
    private void ShareLoad(ReadOnlySpan<bool> set)
    {
        _rowPasses += _tableRows;
        for (var r = 0; r < RowCount; r++)
        {
            _xl[r] = set[r] ? _factorLambda[r] : 0f;
            _xlMag[r] = set[r] ? _factorLambdaMag[r] : 0f;
        }
        for (var s = 0; s < _tableRows; s++)
        {
            var load = _factorLambda[_tableRow[s]];
            if (load == 0f || set[_tableRow[s]]) continue;
            var mag = _factorLambdaMag[_tableRow[s]];
            var at = s * RowCount;
            for (var r = 0; r < RowCount; r++)
            {
                _xl[r] += _table[at + r] * load;
                _xlMag[r] += MathF.Abs(_table[at + r]) * mag;
            }
        }
    }

    /// <summary>The targets of the factor's kept rows for a face solve: a row that has left the set moves as its dependency's rows ask.</summary>
    private void FaceTargets()
    {
        Grow(ref _faceTarget, RowCount);
        Array.Copy(RowTarget, _faceTarget, RowCount);
        if (!_swapped) return;
        for (var s = 0; s < _tableRows; s++)
        {
            var d = _tableRow[s];
            if (_set[d] || _dep[d]) continue;
            var t = 0f;
            for (var r = 0; r < RowCount; r++) if (_table[s * RowCount + r] != 0f) t += _table[s * RowCount + r] * RowTarget[r];
            _faceTarget[d] = t;
        }
    }

    /// <summary>After a face solve: keeps the factor's multipliers, and shares them out when a swap has moved the kept rows.</summary>
    private void TakeFactorLoad()
    {
        if (!_tabled) return;
        Array.Copy(_xl, _factorLambda, RowCount); Array.Copy(_xlMag, _factorLambdaMag, RowCount);
        if (_swapped) ShareLoad(_set.AsSpan(0, RowCount));
    }

    /// <summary>Whether the swapped rows still answer as the factor does, within the slack tolerance's terms: the kept rows hold their
    /// targets, and their multipliers push each body as the factor's do. A larger residual comes from the rounding of many
    /// swaps, or from a kept row whose dependency holds only to the rank tolerance.</summary>
    private bool SwapsBalance(ReadOnlySpan<bool> set)
    {
        var n = BodyCount * Dof;
        Grow(ref _balance, n); Grow(ref _balanceMag, n);
        Array.Clear(_balance, 0, n); Array.Clear(_balanceMag, 0, n);
        for (var r = 0; r < RowCount; r++)
        {
            if (set[r] && !_inTable[r] && !Touches(r, _v)) return false;
            var change = _xl[r] - _factorLambda[r];
            if (change == 0f) continue;
            var size = MathF.Abs(_xl[r]) + MathF.Abs(_factorLambda[r]);
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                for (var k = 0; k < Dof; k++)
                {
                    _balance[EntryBody[e] * Dof + k] += EntryJ[e * Dof + k] * change;
                    _balanceMag[EntryBody[e] * Dof + k] += MathF.Abs(EntryJ[e * Dof + k]) * size;
                }
        }
        for (var i = 0; i < n; i++)
            if (!(MathF.Abs(_balance[i]) <= ViolationTolerance * BodyMass[i] + (8f * Epsilon + RoundingTolerance) * _balanceMag[i])) return false;
        return true;
    }

    // ---- releases that move the bodies ----------------------------------------------------------------------------------------
    /// <summary>The unit release of q (its own speed 1, every other kept row's 0) as targets of the rows the factor kept.</summary>
    private void UnitTargets(int q)
    {
        Grow(ref _unitTarget, RowCount);
        Array.Clear(_unitTarget, 0, RowCount);
        _unitTarget[q] = 1f;
        for (var s = 0; _swapped && s < _tableRows; s++) _unitTarget[_tableRow[s]] = _table[s * RowCount + q];
    }

    /// <summary>The impulse on q that its unit release takes, read over the rows the factor kept.</summary>
    private float UnitRate()
    {
        var rate = 0f;
        for (var i = 0; i < _m; i++) rate += _unitTarget[_rows[i]] * _xl[_rows[i]];
        return rate;
    }

    /// <summary>The rows beside the set that q's release moves (c_dq ≠ 0) are no longer beside it; the others stay at rest.</summary>
    private void OpenBeside(ReadOnlySpan<bool> set, int q)
    {
        FillTable(set);
        for (var s = 0; s < _tableRows; s++) if (_beside[_tableRow[s]]) _beside[_tableRow[s]] = Carries(s, q) == 0;
    }
}
