using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>Method step 4 of the kernel (Solver Annex): friction only brakes. Relax starts each <c>Coulomb</c> block at its impulse of
/// the substep before. When the sliding has turned round since, that impulse pushes the body along, and the one sweep, which steps by
/// the mobility of the free body, takes little of it back while neighbours hold the body. The step finds such a pass by its energy and
/// takes back the impulses that push.</summary>
internal sealed partial class IslandKernel
{
    /// <summary>The velocities before any <c>Coulomb</c> impulse, and the pass's solution as step 3 left it.</summary>
    private Vector3[] _coldV = [], _coldW = [], _gripV = [], _gripW = [];
    private float[] _gripLambda = [];
    /// <summary>The <c>Coulomb</c> rows whose impulses are taken back.</summary>
    private bool[] _pushing = [];

    /// <summary>Lets the <c>Coulomb</c> rows of a solved Relax pass give the island no energy. While they give some, the blocks that push
    /// along their sliding are taken back: the exact rows are solved without them, and the pass ends on the straight line between that
    /// solution and step 3's where the energy given is least. Both ends meet the contacts and joints, so every point between does. If
    /// that uncovers other blocks that push, they join and the line is drawn again; with every block taken back nothing is given, so
    /// this ends. False when a solve was not finite.</summary>
    private bool TakeBackPushing(RowView view, int exactRows)
    {
        if (!(Power(view) > 0f)) return true;
        ColdStart(view);
        if (!(Given(view) > 0f)) return true;
        var rows = view.RowCount; var bodies = view.BodyCount;
        Grow(ref _gripV, bodies); Grow(ref _gripW, bodies); Grow(ref _gripLambda, rows); Grow(ref _pushing, rows);
        Array.Copy(_v, _gripV, bodies); Array.Copy(_w, _gripW, bodies); Array.Copy(_result.Lambda, _gripLambda, rows);
        Array.Clear(_pushing, 0, rows);
        var given = true;
        var part = 0f;
        while (given && AddPushing(view))
        {
            if (!SolveWithoutPushing(view, exactRows)) return false;
            (part, given) = WhereLeastIsGiven(view);
        }
        for (var b = 0; b < bodies; b++)
        {
            _v[b] += part * (_gripV[b] - _v[b]);
            _w[b] += part * (_gripW[b] - _w[b]);
        }
        for (var r = 0; r < rows; r++) _result.Lambda[r] += part * (_gripLambda[r] - _result.Lambda[r]);
        return true;
    }

    /// <summary>Σλ·(J·v − target) over the <c>Coulomb</c> rows: what they give at the present velocities, less what the surfaces they
    /// drive pay for.</summary>
    private float Power(RowView view)
    {
        var sum = 0f;
        for (var r = 0; r < view.RowCount; r++)
            if (_admitted[r] && IsSweepRow(view, r) && _result.Lambda[r] != 0f)
                sum += _result.Lambda[r] * (view.RowVelocity(r, _v, _w) - view.Target[r]);
        return sum;
    }

    /// <summary>The energy (J) the <c>Coulomb</c> rows give the island at the present velocities: their <see cref="Power"/> less
    /// ½|Δv|²_M of the pass. An exact row gives none beyond its target.</summary>
    private float Given(RowView view)
    {
        var sum = Power(view);
        for (var b = 0; b < view.BodyCount; b++)
        {
            Vector3 dv = _v[b] - _coldV[b], dw = _w[b] - _coldW[b];
            sum -= .5f * Product(view, b, dv, dw, dv, dw);
        }
        return sum;
    }

    /// <summary>The view's start velocities without the start impulses of its <c>Coulomb</c> rows.</summary>
    private void ColdStart(RowView view)
    {
        Grow(ref _coldV, view.BodyCount); Grow(ref _coldW, view.BodyCount);
        Array.Copy(view.Velocity, _coldV, view.BodyCount); Array.Copy(view.Spin, _coldW, view.BodyCount);
        for (var r = 0; r < view.RowCount; r++)
            if (IsSweepRow(view, r)) Apply(view, r, -view.StartImpulse[r], _coldV, _coldW);
    }

    /// <summary>Adds every block whose step 3 impulses push along its sliding at the present velocities to the ones taken back, and says
    /// whether there was one.</summary>
    private bool AddPushing(RowView view)
    {
        var added = false;
        for (var first = 0; first < view.RowCount; first++)
        {
            if (!_admitted[first] || !IsSweepRow(view, first) || _pushing[first] || !IsBlockHead(view, first)) continue;
            var power = 0f;
            for (var r = first; r >= 0; r = _nextInBlock[r]) power += _gripLambda[r] * (view.RowVelocity(r, _v, _w) - view.Target[r]);
            if (!(power > 0f)) continue;
            for (var r = first; r >= 0; r = _nextInBlock[r]) _pushing[r] = true;
            added = true;
        }
        return added;
    }

    private bool IsBlockHead(RowView view, int r) => view.CoulombBlock[r] < 0 || _blockHead[view.CoulombBlock[r]] == r;

    /// <summary>Solves the exact rows from the start with every <c>Coulomb</c> impulse of step 3 but the pushing ones.</summary>
    private bool SolveWithoutPushing(RowView view, int exactRows)
    {
        Array.Copy(_coldV, _v, view.BodyCount); Array.Copy(_coldW, _w, view.BodyCount);
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!_admitted[r] || !IsSweepRow(view, r)) continue;
            _result.Lambda[r] = _pushing[r] ? 0f : _gripLambda[r];
            Apply(view, r, _result.Lambda[r], _v, _w);
        }
        LoadExact(view, SolverPass.Relax, exactRows, _v, _w, warm: false);
        _result.ReSolve = _exact.Solve();
        if (_result.ReSolve == ExactSolveEnd.NonFinite) return false;
        ReadExact(view, exactRows, _v, _w);
        return true;
    }

    /// <summary>How far from the solution without the pushing blocks towards step 3's the least energy is given, and whether some is still
    /// given there. Along the way it is a parabola that opens upwards.</summary>
    private (float Part, bool Given) WhereLeastIsGiven(RowView view)
    {
        var without = Given(view);
        float slope = 0f, curve = 0f;
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!_admitted[r] || !IsSweepRow(view, r) || _gripLambda[r] == 0f) continue;
            var speed = view.RowVelocity(r, _v, _w);
            var change = _gripLambda[r] * (view.RowVelocity(r, _gripV, _gripW) - speed);
            if (!_pushing[r]) { slope += change; continue; }
            slope += _gripLambda[r] * (speed - view.Target[r]);
            curve += change;
        }
        for (var b = 0; b < view.BodyCount; b++)
        {
            Vector3 dv = _gripV[b] - _v[b], dw = _gripW[b] - _w[b];
            slope -= Product(view, b, _v[b] - _coldV[b], _w[b] - _coldW[b], dv, dw);
            curve -= .5f * Product(view, b, dv, dw, dv, dw);
        }
        var part = curve > 0f ? Math.Clamp(-slope / (2f * curve), 0f, 1f) : 0f;
        return (part, without + part * (slope + part * curve) > 0f);
    }

    /// <summary>Body <paramref name="b"/>'s part of the mass-weighted product of two velocity fields; half of a field's product with
    /// itself is its kinetic energy.</summary>
    private static float Product(RowView view, int b, Vector3 v, Vector3 w, Vector3 otherV, Vector3 otherW)
    {
        var sum = Vector3.Dot(v, otherV) / view.InverseMass[b];
        for (var k = 0; k < 3; k++)
        {
            var inverse = Component(view.InversePrincipalMoment[b], k);
            var axis = view.PrincipalAxis[3 * b + k];
            if (inverse > 0f) sum += Vector3.Dot(axis, w) * Vector3.Dot(axis, otherW) / inverse;
        }
        return sum;
    }
}
