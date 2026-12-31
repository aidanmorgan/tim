namespace CuriousContraptions.Simulation.Rows;

/// <summary>The order in which rows join and leave the working set (Solver Annex, Termination): one ascent of the dual objective. Every
/// row carries a load that never leaves its bounds. The loads move towards the loads of the working set's face; the first to reach its
/// bound leaves with it, and a violated row joins only at a face all loads have reached. Every step raises the dual objective or, at a
/// degenerate row, leaves it, so a load found once is not given back.</summary>
internal sealed partial class ExactRowSolver
{
    /// <summary>Each row's load, always within its bounds: a box row outside the working set carries its bound.</summary>
    private float[] _load = [];
    /// <summary>How the rows' loads change with the load of one row while the kept rows hold their targets.</summary>
    private float[] _way = [];
    private float[] _loadVelocity = [], _depth = [];
    /// <summary>The dependent members whose target the kept rows' targets do not meet, by the last factor.</summary>
    private bool[] _unmet = [];
    /// <summary>The rows that already moved alone at the present face.</summary>
    private bool[] _asked = [];
    /// <summary>Whether a load moved for one of them: a violated row that some distance meets, unless the face changes.</summary>
    private bool _moved;
    private bool[] _bodyTaken = [];
    /// <summary>The present face, and the factorised working sets the ascent has used.</summary>
    private ulong _face;
    private int _turns;

    private void StartAscent(ReadOnlySpan<bool> set)
    {
        _history.Clear(); _face = 0; _turns = 0;
        Grow(ref _load, RowCount); Grow(ref _way, RowCount); Grow(ref _depth, RowCount); Grow(ref _unmet, RowCount); Grow(ref _asked, RowCount);
        Grow(ref _loadVelocity, BodyCount * Dof); Grow(ref _bodyTaken, BodyCount);
        for (var r = 0; r < RowCount; r++) _load[r] = IsBox(r) && !set[r] ? BoxBound(r) : 0f;
    }

    /// <summary>From the solved face of <paramref name="set"/> to one where every load is within its bounds and no row is violated that
    /// can still be met.</summary>
    private Step Ascend(Span<bool> set)
    {
        StartAscent(set);
        while (true)
        {
            var step = SettleDependents(set);
            if (step == Step.Done) step = MoveLoads(set) ? Step.Moved : JoinAtFace(set);
            if (step != Step.Moved) return step;
            _capped = ++_turns > _cap;
            if (_capped) return Step.Stopped;
            if (!SolveFace(set)) return Step.Failed;
        }
    }

    // ---- dependent members ----------------------------------------------------------------------------------------------------
    /// <summary>The one-sided members the factor found dependent: an unmet one takes load along its dependency, a loaded one hands its load
    /// over. (An equality row depends on equality rows only, by the pivot order, so the same ones are dependent in every factor.)
    /// Neither changes a velocity, so one factor settles all of them, but for those whose dependency holds a row that has just left.
    /// Done when the kept rows and their face are still those of the factor.</summary>
    private Step SettleDependents(Span<bool> set)
    {
        if (!AnyUnsettled()) return Step.Done;
        VelocityOfLoads();
        var end = Step.Done;
        for (var i = 0; i < _m; i++)
        {
            var d = _rows[i];
            if (!_dep[d] || !OneSided(d) || (!_unmet[d] && _load[d] == 0f)) continue;
            if (SettleDependent(set, d) == Step.Moved) end = Step.Moved;
        }
        if (end == Step.Moved) BoxMomentum(set);
        else SolveWith(Rhs.Full);
        return end;
    }

    private bool AnyUnsettled()
    {
        var any = false;
        for (var i = 0; i < _m; i++)
        {
            var d = _rows[i];
            if (!_dep[d] || !OneSided(d)) continue;
            _unmet[d] = Unmet(d);
            any |= _unmet[d] || _load[d] != 0f;
        }
        return any;
    }

    /// <summary>Moves loads along the dependency of <paramref name="d"/> until a row reaches its bound and leaves with it. When no row can
    /// give way, the kept rows' targets rule out an unloaded unilateral row's, and it leaves without load.</summary>
    private Step SettleDependent(Span<bool> set, int d)
    {
        if (!TakeWay(set, d)) return Step.Moved;
        var sign = Rise(d);
        var (room, first) = Room(sign);
        if (first < 0 && (_load[d] != 0f || IsBox(d))) (room, first) = Room(sign = -sign);
        if (first < 0) { set[d] = false; return Step.Done; }
        MoveAlong(sign * room);
        LeaveAt(set, first, sign * _way[first] < 0f);
        return first == d && IsUnilateral(d) ? Step.Done : Step.Moved;
    }

    /// <summary>The direction of load on <paramref name="d"/> in which the dual objective rises, from what the rows along its dependency
    /// still miss at the present loads. An unloaded unilateral row can only take load.</summary>
    private float Rise(int d)
    {
        if (_load[d] == 0f && IsUnilateral(d)) return 1f;
        var slope = 0f;
        for (var r = 0; r < RowCount; r++) if (_way[r] != 0f) slope += _way[r] * (RowTarget[r] - RowVelocity(r, _loadVelocity));
        return slope >= 0f ? 1f : -1f;
    }

    /// <summary>The velocity the present loads give.</summary>
    private void VelocityOfLoads()
    {
        var n = BodyCount * Dof;
        Array.Copy(Momentum, _loadVelocity, n);
        for (var r = 0; r < RowCount; r++)
        {
            if (_load[r] == 0f) continue;
            for (var e = RowStart[r]; e < RowStart[r + 1]; e++)
                for (var k = 0; k < Dof; k++) _loadVelocity[EntryBody[e] * Dof + k] += EntryJ[e * Dof + k] * _load[r];
        }
        for (var i = 0; i < n; i++) _loadVelocity[i] /= BodyMass[i];
    }

    // ---- loads ----------------------------------------------------------------------------------------------------------------
    private float Lowest(int r) => RowKind[r] switch { ExactRowKind.Unilateral => 0f, ExactRowKind.Box => RowLo[r], _ => float.NegativeInfinity };

    private float Highest(int r) => IsBox(r) ? RowHi[r] : float.PositiveInfinity;

    /// <summary>Whether the face's load of row r lies outside its bounds.</summary>
    private bool Beyond(int r) => _xl[r] < Lowest(r) - LamTol(r) || _xl[r] > Highest(r) + LamTol(r);

    /// <summary>The part of row r's way to its load at the face that ends at its bound.</summary>
    private float PartToBound(int r) => (_load[r] - (_xl[r] < _load[r] ? Lowest(r) : Highest(r))) / (_load[r] - _xl[r]);

    /// <summary>The kept rows' loads move towards the face's until the first reaches its bound; the rows at their bounds leave. False when
    /// all arrive.</summary>
    private bool MoveLoads(Span<bool> set)
    {
        var part = 1f;
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (!_dep[r] && Beyond(r)) part = MathF.Min(part, PartToBound(r));
        }
        var left = false;
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r]) continue;
            if (Beyond(r) && PartToBound(r) <= part) { LeaveAt(set, r, _xl[r] < _load[r]); left = true; }
            else _load[r] = Math.Clamp(_load[r] + part * (_xl[r] - _load[r]), Lowest(r), Highest(r));
        }
        if (left) BoxMomentum(set);
        return left;
    }

    /// <summary>Row r leaves the working set with its load at its lower or upper bound.</summary>
    private void LeaveAt(Span<bool> set, int r, bool lower)
    {
        set[r] = false;
        _load[r] = lower ? Lowest(r) : Highest(r);
        if (IsBox(r)) _bstate[r] = lower ? BoxSide.Lower : BoxSide.Upper;
    }

    /// <summary>Solves for how the kept loads change per unit of load on row <paramref name="q"/>, leaving out shares that are rounding of
    /// the largest. False when one of those rows has left the set since the factor was built.</summary>
    private bool TakeWay(ReadOnlySpan<bool> set, int q)
    {
        SolveWith(Rhs.Direction, q);
        var largest = 1f;
        for (var i = 0; i < _m; i++) if (!_dep[_rows[i]]) largest = MathF.Max(largest, MathF.Abs(_xl[_rows[i]]));
        Array.Clear(_way, 0, RowCount);
        _way[q] = 1f;
        var whole = true;
        for (var i = 0; i < _m; i++)
        {
            var r = _rows[i];
            if (_dep[r] || MathF.Abs(_xl[r]) <= 16f * Epsilon * largest) continue;
            _way[r] = _xl[r];
            whole &= set[r];
        }
        return whole;
    }

    /// <summary>How far the loads can move along the way, in the given direction, and the row that reaches its bound there (−1: none does).</summary>
    private (float Distance, int First) Room(float sign)
    {
        var room = float.PositiveInfinity; var first = -1;
        for (var r = 0; r < RowCount; r++)
        {
            if (_way[r] == 0f || !OneSided(r)) continue;
            var way = sign * _way[r];
            var own = (way < 0f ? _load[r] - Lowest(r) : Highest(r) - _load[r]) / MathF.Abs(way);
            if (own < room) { room = own; first = r; }
        }
        return (room, first);
    }

    private void MoveAlong(float distance)
    {
        for (var r = 0; r < RowCount; r++)
            if (_way[r] != 0f) _load[r] = Math.Clamp(_load[r] + distance * _way[r], Lowest(r), Highest(r));
    }

    // ---- joining --------------------------------------------------------------------------------------------------------------
    /// <summary>All loads have reached the face, whose velocity and multipliers become the solve's. Violated rows join. When that led back
    /// to the same face, their joint start gained nothing there, and one row moves alone. Done when every violated row was asked and no
    /// distance meets one. A face that comes back is a stall: an earlier one, or the present one although a load moved for a row that it
    /// still violates, which is rounding.</summary>
    private Step JoinAtFace(Span<bool> set)
    {
        PruneDependent(set);
        Array.Copy(_xv, _v, BodyCount * Dof);
        TakeMultipliers();
        var face = Hash(set);
        if (face == _face) return JoinDeepest(set) ? Step.Moved : _moved ? Stall() : Step.Done;
        if (!_history.Add(face)) return Stall();
        _face = face; _moved = false;
        Array.Clear(_asked, 0, RowCount);
        return JoinViolated(set) ? Step.Moved : Step.Done;
    }

    private Step Stall()
    {
        _stalled = true;
        return Step.Stopped;
    }

    /// <summary>What meeting row r alone would raise the dual objective by, twice; 0 for a member or a row that is not violated.</summary>
    private float Depth(ReadOnlySpan<bool> set, int r)
    {
        if (set[r] || !OneSided(r)) return 0f;
        var slack = Slack(r, _v);
        return slack < -SlackTol(r, _v) ? slack * slack / Mobility(r) : 0f;
    }

    private int Deepest()
    {
        var deepest = -1; var depth = 0f;
        for (var r = 0; r < RowCount; r++) if (_depth[r] > depth) { depth = _depth[r]; deepest = r; }
        return deepest;
    }

    /// <summary>Violated rows join without load, the deepest first and at most one on each body, because the rows of one contact face are
    /// usually met by one or two of them.</summary>
    private bool JoinViolated(Span<bool> set)
    {
        Array.Clear(_bodyTaken, 0, BodyCount);
        for (var r = 0; r < RowCount; r++) _depth[r] = Depth(set, r);
        var joined = false;
        for (var r = Deepest(); r >= 0; r = Deepest())
        {
            _depth[r] = 0f;
            if (!TakeBodies(r)) continue;
            set[r] = true; joined = true;
            if (IsBox(r)) _bstate[r] = BoxSide.Free;
        }
        if (joined) BoxMomentum(set);
        return joined;
    }

    /// <summary>Takes the bodies of row r for it; false when another row has one of them.</summary>
    private bool TakeBodies(int r)
    {
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++) if (_bodyTaken[EntryBody[e]]) return false;
        for (var e = RowStart[r]; e < RowStart[r + 1]; e++) _bodyTaken[EntryBody[e]] = true;
        return true;
    }

    /// <summary>The deepest violated row that has not yet moved alone here takes load, the kept rows holding, until it is met or a kept
    /// row reaches its bound and leaves. The kinetic energy of the change gives the distance, so rounding cannot turn the load's sign; a
    /// row whose change is within the rank decision's rounding depends on the kept rows, and no distance meets it. False when there is
    /// no such row.</summary>
    private bool JoinDeepest(Span<bool> set)
    {
        for (var r = 0; r < RowCount; r++) _depth[r] = _asked[r] ? 0f : Depth(set, r);
        var q = Deepest();
        if (q < 0) return false;
        _asked[q] = true;
        var slack = Slack(q, _v);
        var sign = IsBox(q) && _bstate[q] == BoxSide.Upper ? -1f : 1f;
        TakeWay(set, q);
        var energy = 0f;
        for (var i = 0; i < BodyCount * Dof; i++) energy += BodyMass[i] * _xv[i] * _xv[i];
        var (distance, first) = Room(sign);
        var own = energy > RankTolerance * RankTolerance * Mobility(q) ? -slack / energy : float.PositiveInfinity;
        if (own < distance) (distance, first) = (own, -1);
        if (!float.IsFinite(distance)) return true;
        _moved = true;
        MoveAlong(sign * distance);
        set[q] = true;
        if (IsBox(q)) _bstate[q] = BoxSide.Free;
        if (first >= 0) LeaveAt(set, first, sign * _way[first] < 0f);
        BoxMomentum(set);
        return true;
    }
}
