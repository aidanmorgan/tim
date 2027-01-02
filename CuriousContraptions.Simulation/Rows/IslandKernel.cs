using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The result of one <c>Solve(view, pass)</c>: each row's impulse in the pass (a sweep row's including its start impulse),
/// each body's velocity change from the view's start velocity, each row's <see cref="RowStatus"/>, and each exact row's final
/// activity and bound side (its warm state for the next substep). Reused by its kernel between calls.</summary>
internal sealed class KernelResult
{
    public int RowCount, BodyCount;
    public float[] Lambda = [];
    public RowStatus[] Status = [];
    public bool[] FinalActive = [];
    public BoxSide[] FinalSide = [];
    public Vector3[] DeltaVelocity = [], DeltaSpin = [];
    /// <summary>How the exact solve (step 1) and the exact re-solve (step 3, when the pass has sweep rows) ended.</summary>
    public ExactSolveEnd FirstSolve, ReSolve;
    public bool HasReSolve;
    /// <summary>A non-finite input or result discarded the pass: no velocity change, every admitted row <see cref="RowStatus.Discarded"/>.</summary>
    public bool Discarded;
    public int AdmittedRows;
    /// <summary>The rows the sweep looked at to gather its blocks: each sweep row once, however large the island is.</summary>
    public int BlockVisits;
    /// <summary>The largest position error |C| over the rows of a dependent equality set whose targets conflicted (Solver Annex,
    /// redundant rows), over its linear rows in metres and its angular rows in radians; 0 when no set conflicted.</summary>
    public float ResidualMetres, ResidualRadians;

    public int WorkCapStops => (FirstSolve == ExactSolveEnd.WorkCapStop ? 1 : 0) + (HasReSolve && ReSolve == ExactSolveEnd.WorkCapStop ? 1 : 0);
    public int Stalls => (FirstSolve == ExactSolveEnd.Stall ? 1 : 0) + (HasReSolve && ReSolve == ExactSolveEnd.Stall ? 1 : 0);
    public int CertificateStops => (FirstSolve == ExactSolveEnd.CertificateStop ? 1 : 0) +
        (HasReSolve && ReSolve == ExactSolveEnd.CertificateStop ? 1 : 0);

    internal void Begin(int rows, int bodies)
    {
        RowCount = rows; BodyCount = bodies;
        Grow(ref Lambda, rows); Grow(ref Status, rows); Grow(ref FinalActive, rows); Grow(ref FinalSide, rows);
        Grow(ref DeltaVelocity, bodies); Grow(ref DeltaSpin, bodies);
        Array.Clear(Lambda, 0, rows); Array.Clear(Status, 0, rows); Array.Clear(FinalActive, 0, rows); Array.Clear(FinalSide, 0, rows);
        Array.Clear(DeltaVelocity, 0, bodies); Array.Clear(DeltaSpin, 0, bodies);
        FirstSolve = ExactSolveEnd.Converged; ReSolve = ExactSolveEnd.Converged; HasReSolve = false; Discarded = false; AdmittedRows = 0; BlockVisits = 0;
        ResidualMetres = 0f; ResidualRadians = 0f;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }
}

/// <summary>L6, the one kernel (Physics Core §5.5 kernel contract, §8 Solver Annex). Each call solves the rows the pass admits (pass
/// mask holding the pass): (1) an exact solve of the exact rows (every row but a <c>Coulomb</c> row: equality,
/// unilateral and box rows, and each <c>Declared</c> row as a compliant row J·v + γλ = b, its declared compliance γ = 1/(h(hk + c))
/// on its own diagonal, carried as one extra degree of freedom of mass 1/γ that only its row reaches) by
/// <see cref="ExactRowSolver"/>; (2) one projected sweep over the <c>Coulomb</c> blocks in canonical order, each bounded by the
/// normal impulses of step 1 and projected inside its ball; (3) an exact re-solve from the pass's start velocity plus the sweep's
/// Δv, whose impulses replace step 1's; (4) in Relax, whose blocks start at their previous impulses, blocks that push instead of
/// braking are taken back (<see cref="TakeBackPushing"/>). A pass with no <c>Coulomb</c> rows is step 1 alone.</summary>
internal sealed partial class IslandKernel
{
    private const int Dof = 6;
    private readonly ExactRowSolver _exact = new();
    private readonly KernelResult _result = new();
    private int[] _exactIndex = [], _exactRow = [];
    private bool[] _admitted = [], _projected = [];
    private Vector3[] _v = [], _w = [], _v1 = [], _w1 = [];
    /// <summary>Each degree of freedom's generalized velocity as the exact solve starts from it (M⁻¹·<c>Momentum</c>), and whether an
    /// exact row's Jacobian acts on it.</summary>
    private float[] _loaded = [];
    private bool[] _moved = [];
    private float[] _firstLambda = [];
    /// <summary>Each block's first sweep row, by block number, and each sweep row's next one in its block (-1 for none).</summary>
    private int[] _blockHead = [], _nextInBlock = [];
    /// <summary>Each row's friction patch, by the patch's first normal row; negative for a row without one of its own.</summary>
    private int[] _patch = [];

    public KernelResult Solve(RowView view, SolverPass pass)
    {
        var rows = view.RowCount; var bodies = view.BodyCount;
        _result.Begin(rows, bodies);
        Grow(ref _exactIndex, rows); Grow(ref _admitted, rows); Grow(ref _projected, rows); Grow(ref _firstLambda, rows);
        // A Coulomb row's normal row not admitted in this pass contributes no capacity, never a previous call's impulse.
        Array.Clear(_firstLambda, 0, rows);
        Grow(ref _v, bodies); Grow(ref _w, bodies); Grow(ref _v1, bodies); Grow(ref _w1, bodies);
        var (exactRows, sweepRows) = Admit(view, pass);
        view.Velocity.AsSpan(0, bodies).CopyTo(_v); view.Spin.AsSpan(0, bodies).CopyTo(_w);
        if (exactRows > 0)
        {
            LoadExact(view, pass, exactRows, _v, _w, warm: true);
            _result.FirstSolve = _exact.Solve();
            if (_result.FirstSolve == ExactSolveEnd.NonFinite) return Discard(view);
            ReadExact(view, exactRows, _v, _w);
        }
        for (var i = 0; i < exactRows; i++) _firstLambda[_exactRow[i]] = _exact.Lambda[i];
        if (sweepRows > 0)
        {
            Array.Copy(_v, _v1, bodies); Array.Copy(_w, _w1, bodies);
            Sweep(view);
            if (exactRows > 0)
            {
                // Step 3 starts from the pass's start velocity plus the sweep's Δv, warm from step 1's final face.
                for (var b = 0; b < bodies; b++)
                {
                    _v[b] = view.Velocity[b] + (_v[b] - _v1[b]);
                    _w[b] = view.Spin[b] + (_w[b] - _w1[b]);
                }
                LoadExact(view, pass, exactRows, _v, _w, warm: false);
                _result.HasReSolve = true;
                _result.ReSolve = _exact.Solve();
                if (_result.ReSolve == ExactSolveEnd.NonFinite) return Discard(view);
                ReadExact(view, exactRows, _v, _w);
                if (pass == SolverPass.Relax && !TakeBackPushing(view, exactRows)) return Discard(view);
            }
        }
        return Finish(view);
    }

    /// <summary>Marks the rows that act in this pass, numbers those of the exact solve, and counts both kinds.</summary>
    private (int Exact, int Sweep) Admit(RowView view, SolverPass pass)
    {
        var rows = view.RowCount;
        var exactRows = 0; var sweepRows = 0;
        var passBit = (RowPasses)(1 << (int)pass);
        for (var r = 0; r < rows; r++)
        {
            _admitted[r] = (view.PassMask[r] & passBit) != 0;
            // A Declared row with no stiffness and no damping exerts nothing (its compliance is infinite): it is not solved.
            if (_admitted[r] && view.Softness[r] == RowSoftness.Declared &&
                !(view.Step * (view.Step * view.Stiffness[r] + view.Damping[r]) > 0f))
                _admitted[r] = false;
            _exactIndex[r] = -1;
            if (!_admitted[r]) continue;
            _result.AdmittedRows++;
            if (IsSweepRow(view, r)) sweepRows++;
            else _exactIndex[r] = exactRows++;
        }
        Grow(ref _exactRow, exactRows);
        for (var r = 0; r < rows; r++) if (_exactIndex[r] >= 0) _exactRow[_exactIndex[r]] = r;
        FindPatches(view);
        return (exactRows, sweepRows);
    }

    /// <summary>Gives each exact row the friction patch that alone reads its load, named by the patch's first normal row: a patch's
    /// friction and rolling blocks list the same rows. A row that no admitted block reads, or several patches do, gets none.</summary>
    private void FindPatches(RowView view)
    {
        const int none = -1, several = -2;
        Grow(ref _patch, view.RowCount);
        Array.Fill(_patch, none, 0, view.RowCount);
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!_admitted[r] || !IsSweepRow(view, r) || view.NormalCount[r] == 0) continue;
            var start = view.NormalStart[r];
            var patch = view.NormalRows[start];
            for (var i = start; i < start + view.NormalCount[r]; i++)
            {
                var normal = view.NormalRows[i];
                _patch[normal] = _patch[normal] == none || _patch[normal] == patch ? patch : several;
            }
        }
    }

    private static bool IsSweepRow(RowView view, int r) => view.Bound[r] == RowBoundKind.Coulomb;

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }

    /// <summary>The exact row's bound in this pass: its fixed or resolved {lo, hi}; in PostBounce and Kick a box row keeps only what
    /// the earlier passes after Push left, [min(0, lo − λ_R), max(0, hi − λ_R)].</summary>
    private static (float Lo, float Hi) ExactBound(RowView view, SolverPass pass, int r)
    {
        float lo = view.Lower[r], hi = view.Upper[r];
        var equality = float.IsNegativeInfinity(lo) && float.IsPositiveInfinity(hi);
        var unilateral = lo == 0f && float.IsPositiveInfinity(hi);
        if (equality || unilateral) return (lo, hi);
        if (pass is SolverPass.PostBounce or SolverPass.Kick)
        {
            var earlier = view.EarlierImpulse[r];
            return (MathF.Min(0f, lo - earlier), MathF.Max(0f, hi - earlier));
        }
        return (MathF.Min(0f, lo), MathF.Max(0f, hi));
    }

    private void LoadExact(RowView view, SolverPass pass, int exactRows, Vector3[] v, Vector3[] w, bool warm)
    {
        var bodies = view.BodyCount;
        var compliant = 0;
        for (var i = 0; i < exactRows; i++) if (view.Softness[_exactRow[i]] == RowSoftness.Declared) compliant++;
        _exact.Begin(bodies + compliant, exactRows);
        Grow(ref _loaded, (bodies + compliant) * Dof); Grow(ref _moved, (bodies + compliant) * Dof);
        Array.Clear(_moved, 0, (bodies + compliant) * Dof);
        // A compliant row's own degree of freedom s, of mass 1/γ and start velocity 0: the solve's objective gains ½s²/γ and the row
        // reads J·v + s = b, so its multiplier λ = s/γ meets J·v + γλ = b. Its other five dofs have mass 1 and no Jacobian.
        for (var j = 0; j < compliant; j++)
            for (var k = 0; k < Dof; k++)
            {
                _exact.BodyMass[(bodies + j) * Dof + k] = 1f; _exact.Momentum[(bodies + j) * Dof + k] = 0f;
                _loaded[(bodies + j) * Dof + k] = 0f;
            }
        var nextCompliant = bodies;
        for (var b = 0; b < bodies; b++)
        {
            var mass = 1f / view.InverseMass[b];
            for (var k = 0; k < 3; k++)
            {
                _exact.BodyMass[b * Dof + k] = mass;
                _exact.Momentum[b * Dof + k] = mass * Component(v[b], k);
                var axis = view.PrincipalAxis[3 * b + k];
                var inverse = Component(view.InversePrincipalMoment[b], k);
                var moment = inverse > 0f ? 1f / inverse : 1f;
                _exact.BodyMass[b * Dof + 3 + k] = moment;
                _exact.Momentum[b * Dof + 3 + k] = moment * Vector3.Dot(axis, w[b]);
            }
            for (var i = b * Dof; i < (b + 1) * Dof; i++) _loaded[i] = _exact.Momentum[i] / _exact.BodyMass[i];
        }
        for (var i = 0; i < exactRows; i++)
        {
            var r = _exactRow[i];
            _exact.BeginRow(i);
            for (var e = view.EntryStart[r]; e < view.EntryStart[r] + view.EntryCount[r]; e++)
            {
                var b = view.EntryBody[e];
                var x = _exact.AddEntry(b);
                var lin = view.EntryTranslation[e]; var ang = view.EntryAngular[e];
                _exact.EntryJ[x * Dof] = lin.X; _exact.EntryJ[x * Dof + 1] = lin.Y; _exact.EntryJ[x * Dof + 2] = lin.Z;
                for (var k = 0; k < 3; k++)
                    _exact.EntryJ[x * Dof + 3 + k] = Component(view.InversePrincipalMoment[b], k) > 0f
                        ? Vector3.Dot(view.PrincipalAxis[3 * b + k], ang) : 0f;
                for (var k = 0; k < Dof; k++) _moved[b * Dof + k] |= _exact.EntryJ[x * Dof + k] != 0f;
            }
            _exact.RowTarget[i] = view.Target[r];
            if (view.Softness[r] == RowSoftness.Declared)
            {
                // The Declared(k, c, v_T) law J·v + k/(hk + c)·C + λ/(h(hk + c)) = c·v_T/(hk + c) (Physics Core §5.5).
                var soft = view.Step * view.Stiffness[r] + view.Damping[r];
                var d = nextCompliant++;
                _exact.BodyMass[d * Dof] = view.Step * soft;
                var x = _exact.AddEntry(d);
                _exact.EntryJ[x * Dof] = 1f;
                _moved[d * Dof] = true;
                _exact.RowTarget[i] = (view.Damping[r] * view.Target[r] - view.Stiffness[r] * view.Error[r]) / soft;
            }
            var (lo, hi) = ExactBound(view, pass, r);
            var equality = float.IsNegativeInfinity(lo) && float.IsPositiveInfinity(hi);
            var unilateral = lo == 0f && float.IsPositiveInfinity(hi);
            _exact.RowKind[i] = equality ? ExactRowKind.Equality : unilateral ? ExactRowKind.Unilateral : ExactRowKind.Box;
            _exact.RowLo[i] = lo; _exact.RowHi[i] = hi;
            _exact.RowCap[i] = pass == SolverPass.Push ? view.PushCap[r] : float.PositiveInfinity;
            _exact.RowPatch[i] = _patch[r];
            if (warm)
            {
                _exact.RowActive[i] = view.WarmActive[r];
                _exact.RowState[i] = _exact.RowKind[i] == ExactRowKind.Box ? view.WarmSide[r] : BoxSide.Free;
            }
            else
            {
                _exact.RowActive[i] = _result.FinalActive[r];
                _exact.RowState[i] = _result.FinalSide[r];
            }
        }
        _exact.EndRows();
    }

    /// <summary>Applies the exact solve's change to <paramref name="v"/> and <paramref name="w"/>: each degree of freedom an exact row
    /// acts on moves by its generalized velocity's change from the one the solve started from, and every other keeps its velocity
    /// exactly (M is diagonal, so no impulse reaches it). Reading back absolute velocities instead would round-trip every body's
    /// velocity through its momentum and its world principal axes on every solve, an error of an ulp of the speed each time that
    /// spun up a ball turning about its contact normal.</summary>
    private void ReadExact(RowView view, int exactRows, Vector3[] v, Vector3[] w)
    {
        for (var b = 0; b < view.BodyCount; b++)
        {
            v[b] += new Vector3(Change(b * Dof), Change(b * Dof + 1), Change(b * Dof + 2));
            var spin = Vector3.Zero;
            for (var k = 0; k < 3; k++)
                if (_moved[b * Dof + 3 + k]) spin += view.PrincipalAxis[3 * b + k] * Change(b * Dof + 3 + k);
            w[b] += spin;
        }
        for (var i = 0; i < exactRows; i++)
        {
            var r = _exactRow[i];
            _result.Lambda[r] = _exact.Lambda[i];
            _result.FinalActive[r] = _exact.RowActive[i];
            _result.FinalSide[r] = _exact.RowState[i];
            if (!_exact.RowFitted[i]) continue;
            var residual = MathF.Abs(view.Error[r]);
            if (view.Measure[r] == RowMeasure.Angular) _result.ResidualRadians = MathF.Max(_result.ResidualRadians, residual);
            else _result.ResidualMetres = MathF.Max(_result.ResidualMetres, residual);
        }
    }

    private float Change(int i) => _moved[i] ? _exact.Velocity[i] - _loaded[i] : 0f;

    private static float Component(Vector3 v, int k) => k == 0 ? v.X : k == 1 ? v.Y : v.Z;

    // ------------------------------------------------------------------ step 2: the projected sweep
    /// <summary>Links each admitted <c>Coulomb</c> row to the next one of its block in row order, so that a block finds its rows
    /// without walking over all others of its island. Admission changes from pass to pass, so each sweep links anew. Block numbers
    /// count over the whole table, so only the heads of this view's own blocks are reset.</summary>
    private void LinkBlocks(RowView view)
    {
        var blocks = 0;
        for (var r = 0; r < view.RowCount; r++) blocks = Math.Max(blocks, view.CoulombBlock[r] + 1);
        Grow(ref _blockHead, blocks); Grow(ref _nextInBlock, view.RowCount);
        for (var r = 0; r < view.RowCount; r++) if (view.CoulombBlock[r] >= 0) _blockHead[view.CoulombBlock[r]] = -1;
        for (var r = view.RowCount - 1; r >= 0; r--)
        {
            _nextInBlock[r] = -1;
            var block = view.CoulombBlock[r];
            if (!_admitted[r] || !IsSweepRow(view, r) || block < 0) continue;
            _nextInBlock[r] = _blockHead[block];
            _blockHead[block] = r;
        }
    }

    private void Sweep(RowView view)
    {
        LinkBlocks(view);
        Array.Clear(_projected, 0, view.RowCount);
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!_admitted[r] || _exactIndex[r] >= 0 || _projected[r]) continue;
            ProjectCoulombBlock(view, r);
        }
    }

    /// <summary>The projected sweep's update of one row (Solver Annex, method step 2 and the stop rule): the impulse that zeroes the
    /// row's <paramref name="residual"/> along its <paramref name="mobility"/>, clamped to the row's bound: the exact minimiser of the
    /// solve's dual objective along that row, so a sweep of these updates never raises it.</summary>
    public static float ProjectRow(float impulse, float residual, float mobility, float lo, float hi) =>
        Math.Clamp(impulse - residual / mobility, lo, hi);

    /// <summary>One <c>Coulomb</c> block (a friction patch's rows, or one rolling row): the exact minimiser of its rows inside the
    /// ball of radius coefficient × N, N the summed step-1 impulse of its normal rows, each times its weight (never below 0).</summary>
    private void ProjectCoulombBlock(RowView view, int first)
    {
        Span<int> block = stackalloc int[3];
        var count = 0;
        for (var r = first; r >= 0 && count < 3; r = _nextInBlock[r])
        {
            _result.BlockVisits++;
            block[count++] = r;
            _projected[r] = true;
        }
        var normal = 0f;
        for (var i = view.NormalStart[first]; i < view.NormalStart[first] + view.NormalCount[first]; i++)
            normal += view.NormalShare[i] * _firstLambda[view.NormalRows[i]];
        var capacity = view.Coefficient[first] * MathF.Max(0f, normal);
        Span<float> mass = stackalloc float[9]; Span<float> vectors = stackalloc float[9]; Span<float> values = stackalloc float[3];
        Span<float> current = stackalloc float[3]; Span<float> free = stackalloc float[3];
        for (var i = 0; i < 3; i++)
        {
            current[i] = i < count ? view.StartImpulse[block[i]] : 0f;
            for (var j = 0; j < 3; j++) mass[i * 3 + j] = i < count && j < count ? Coupling(view, block[i], block[j]) : i == j ? 1f : 0f;
        }
        for (var i = 0; i < 3; i++)
        {
            if (i >= count) { free[i] = 0f; continue; }
            var f = view.RowVelocity(block[i], _v, _w) - view.Target[block[i]];
            for (var j = 0; j < count; j++) f -= mass[i * 3 + j] * current[j];
            free[i] = f;
        }
        CoulombProjection.Diagonalize(mass, vectors, values);
        var next = CoulombProjection.Project(vectors, values, new Vector3(free[0], free[1], free[2]), capacity);
        for (var i = 0; i < count; i++)
        {
            var value = Component(next, i);
            Apply(view, block[i], value - current[i], _v, _w);
            _result.Lambda[block[i]] = value;
            _result.Status[block[i]] = capacity <= 0f ? RowStatus.Inactive :
                next.Length() >= capacity * (1f - 1e-6f) ? RowStatus.AtUpperBound : RowStatus.Active;
        }
    }

    /// <summary>J_i M⁻¹ J_jᵀ over the bodies the two rows share.</summary>
    private static float Coupling(RowView view, int i, int j)
    {
        var s = 0f;
        for (var a = view.EntryStart[i]; a < view.EntryStart[i] + view.EntryCount[i]; a++)
            for (var b = view.EntryStart[j]; b < view.EntryStart[j] + view.EntryCount[j]; b++)
            {
                var body = view.EntryBody[a];
                if (view.EntryBody[b] != body) continue;
                s += Vector3.Dot(view.EntryTranslation[a], view.EntryTranslation[b]) * view.InverseMass[body] +
                    Vector3.Dot(view.EntryAngular[a], view.InverseInertia(body, view.EntryAngular[b]));
            }
        return s;
    }

    private static float Mobility(RowView view, int r) => Coupling(view, r, r);

    /// <summary>Adds M⁻¹·J_rᵀ·<paramref name="impulse"/> to the velocities.</summary>
    internal static void Apply(RowView view, int r, float impulse, Vector3[] v, Vector3[] w)
    {
        if (impulse == 0f) return;
        for (var e = view.EntryStart[r]; e < view.EntryStart[r] + view.EntryCount[r]; e++)
        {
            var b = view.EntryBody[e];
            v[b] += view.EntryTranslation[e] * (impulse * view.InverseMass[b]);
            w[b] += view.InverseInertia(b, view.EntryAngular[e] * impulse);
        }
    }

    // ------------------------------------------------------------------ results
    private KernelResult Finish(RowView view)
    {
        for (var b = 0; b < view.BodyCount; b++)
        {
            _result.DeltaVelocity[b] = _v[b] - view.Velocity[b];
            _result.DeltaSpin[b] = _w[b] - view.Spin[b];
            if (!float.IsFinite(_result.DeltaVelocity[b].X + _result.DeltaVelocity[b].Y + _result.DeltaVelocity[b].Z +
                _result.DeltaSpin[b].X + _result.DeltaSpin[b].Y + _result.DeltaSpin[b].Z)) return Discard(view);
        }
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!float.IsFinite(_result.Lambda[r])) return Discard(view);
            if (!_admitted[r]) { _result.Status[r] = RowStatus.Inactive; continue; }
            if (_exactIndex[r] >= 0) _result.Status[r] = ExactStatus(r);
        }
        return _result;
    }

    private RowStatus ExactStatus(int r)
    {
        return _result.FinalSide[r] switch
        {
            BoxSide.Upper => RowStatus.AtUpperBound,
            BoxSide.Lower => RowStatus.AtLowerBound,
            _ => _result.FinalActive[r] ? RowStatus.Active : RowStatus.Inactive,
        };
    }

    /// <summary>Kernel postcondition 2: a non-finite result changes no velocity of the view, and every admitted row reports
    /// <see cref="RowStatus.Discarded"/> and commits no warm state.</summary>
    private KernelResult Discard(RowView view)
    {
        _result.Discarded = true;
        for (var b = 0; b < view.BodyCount; b++) { _result.DeltaVelocity[b] = Vector3.Zero; _result.DeltaSpin[b] = Vector3.Zero; }
        for (var r = 0; r < view.RowCount; r++)
        {
            _result.Lambda[r] = 0f;
            _result.FinalActive[r] = false;
            _result.FinalSide[r] = BoxSide.Free;
            _result.Status[r] = _admitted[r] ? RowStatus.Discarded : RowStatus.Inactive;
        }
        return _result;
    }
}
