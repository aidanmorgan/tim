namespace CuriousContraptions.Simulation.Rows;

/// <summary>The final face of an exact solve (Solver Annex, Terms), and the test whether the kept rows already span a row that joins
/// it.</summary>
internal sealed partial class ExactRowSolver
{
    private bool[] _setCertified = [];
    private float[] _vCertified = [], _remainder = [];
    /// <summary>The unilateral rows the next solve starts with: those the returned face's factor kept. The redundant touching rows are
    /// left out, because a start with them has to find an independent choice again.</summary>
    private bool[] _warm = [];

    /// <summary>The final face: every touching unilateral row joins. When the kept rows span them all, the face minimiser stands and no
    /// new factor is built; otherwise the rank decision picks the basis, and the face is solved again until none joins. A face with an
    /// unmet dependent member, a newly violated row or another motion returns the certified face minimiser whole instead.</summary>
    private Step FinalFace(Span<bool> set)
    {
        var nb = BodyCount * Dof;
        Grow(ref _setCertified, RowCount); Grow(ref _vCertified, nb);
        set.CopyTo(_setCertified); set.CopyTo(_warm);
        Array.Copy(_v, _vCertified, nb);
        while (JoinTouching(set))
        {
            if (!SolveFace(set)) return Step.Failed;
            if (AnyUnmet() || AnyViolated() || ChangesMotion())
            {
                _setCertified.AsSpan(0, RowCount).CopyTo(set);
                _setCertified.AsSpan(0, RowCount).CopyTo(_warm);
                Array.Copy(_vCertified, _v, nb);
                return Step.Done;
            }
            Array.Copy(_xv, _v, nb);
            for (var r = 0; r < RowCount; r++) _warm[r] = set[r] && !_dep[r];
        }
        return Step.Done;
    }

    /// <summary>The touching unilateral rows join. Whether that needs a new factor: rows that the kept rows span already hold with them,
    /// unless they are violated.</summary>
    private bool JoinTouching(Span<bool> set)
    {
        var spanned = true;
        for (var r = 0; r < RowCount; r++)
        {
            if (set[r] || !IsUnilateral(r) || Slack(r, _v) > SlackTol(r, _v)) continue;
            set[r] = true;
            spanned = spanned && Slack(r, _v) >= -SlackTol(r, _v) && (_dep[r] || Spans(r));
        }
        return !spanned;
    }

    private bool AnyUnmet()
    {
        for (var i = 0; i < _m; i++) if (Unmet(_rows[i])) return true;
        return false;
    }

    /// <summary>Whether the face solved last violates a row, apart from those the certified face could not meet either.</summary>
    private bool AnyViolated()
    {
        for (var r = 0; r < RowCount; r++) if (!_asked[r] && OneSided(r) && Slack(r, _xv) < -SlackTol(r, _xv)) return true;
        return false;
    }

    /// <summary>Whether the face solved last moves the bodies differently from the certified face: the kinetic energy of the difference is
    /// beyond <see cref="RoundingTolerance"/> of the energies of the start and of the certified face. A touching row that is nearly
    /// redundant can only be met exactly by a large motion, although its slack is rounding.</summary>
    private bool ChangesMotion()
    {
        float change = 0f, whole = 0f;
        for (var i = 0; i < BodyCount * Dof; i++)
        {
            var difference = _xv[i] - _vCertified[i];
            change += BodyMass[i] * difference * difference;
            whole += Momentum[i] * Momentum[i] / BodyMass[i] + BodyMass[i] * _vCertified[i] * _vCertified[i];
        }
        return change > RoundingTolerance * whole;
    }

    /// <summary>Whether the kept rows span row r: it passes through the factor's eliminations, body by body, with the rank decision a
    /// build would take, and leaves no remainder beyond <see cref="RankTolerance"/> of its running magnitude.</summary>
    private bool Spans(int r)
    {
        var n = BodyCount * Dof;
        Grow(ref _remainder, n);
        Array.Clear(_remainder, 0, n);
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
            for (var q = 0; q < Dof; q++) _remainder[EntryBody[e] * Dof + q] += _js[e * Dof + q];
        var scale = _rowRef[r];
        for (var k = 0; k < BodyCount; k++)
        {
            var f = _fronts[k];
            var own = _remainder.AsSpan(f.Body * Dof, Dof);
            // A remainder of rounding is passed over; one between rounding and the rank tolerance is eliminated further.
            if (Largest(own) <= Epsilon * scale) continue;
            scale = TakePivotRows(f, own, scale);
            if (Largest(own) > RankTolerance * scale) return false;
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
}
