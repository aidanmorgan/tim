using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>S's pass orchestration of one substep (Physics Core §4 steps 4–7, §5.5 row laws, §5.6): after L4 has written the row
/// table and the body table (velocities after the L2S loads), <see cref="Push"/> runs L5 and Push, and <see cref="Finish"/>, after L7
/// has integrated positions with the Push velocities, runs Relax, the restitution groups' PostBounce with the L7 energy cap, Clamp 2
/// and the warm commit. It is driven by built tables through the solver kernel test interface and by the step scheduler alike.
/// <list type="bullet">
/// <item>Warm application before Push: an exact row (<c>Declared</c> rows among them) takes its previous activity and bound side and no
/// impulse; each <c>Coulomb</c> block (friction patches and rolling rows, by their pair and a matching patch normal) is warm-applied
/// with its accumulated impulses clamped to its coefficient times the previous substep's committed normal total, into the velocity
/// both Push and Relax start from.</item>
/// <item>Push solves each island from that velocity; its velocities only move positions (L7 integrates them) and are then discarded.</item>
/// <item>Relax solves each island's totals from the substep-start velocity after the loads, re-applying the same warm impulses, so
/// Push's impulses are never counted again.</item>
/// <item>A contact normal row bounces when it carried a positive Relax impulse, its pair restitution is positive and its approach speed
/// (measured before the substep's loads) exceeds its pair's bounce threshold; its PostBounce target is e·v_approach. L7 forms the
/// restitution groups those rows seed, solves one PostBounce pass per group from the Relax velocities (a box row keeping only the bound
/// Relax left) and caps each group's kinetic energy at max(E_relaxed, E_start + W_Relax) + W_PostBounce, E_start its kinetic energy
/// before the substep's loads plus its gravity work over the substep's displacement, scaling the pass's velocity change and impulse
/// increments by one factor.</item>
/// <item>Clamp 2 then bounds every body's speed and spin; the committed impulse of a row is its total over the passes after Push, and
/// the warm state of the next substep is committed from it (an exact row's activity and side from Relax). A discarded pass commits
/// nothing for its rows, which start cold, and its island's bodies keep their velocities from before the warm impulses were applied,
/// so no impulse that no row records moves them.</item>
/// <item>A sleeping component's rows (L5's sleep rule) are solved by no pass: each commits again the impulse, activity and side it
/// last committed, so its sensors read its last committed loads and it wakes with its warm states, and its bodies keep zero
/// velocities. The contact rows of a stored island (<see cref="RestingIslands"/>) are not in the table at all.</item>
/// </list></summary>
internal sealed class SubstepPasses
{
    public readonly IslandPartition Islands = new();
    public readonly RestitutionGroups Groups = new();
    private readonly IslandKernel _kernel = new();
    /// <summary>The view of the restitution group being solved; an island's is the partition's.</summary>
    private readonly RowView _view = new();
    private readonly RowPassState _state = new();

    private Vector3[] _coldV = [], _coldW = [], _startV = [], _startW = [], _v = [], _w = [];
    /// <summary>Each body's Push velocity and spin (body-table index), which L7 integrates positions with.</summary>
    public Vector3[] PushVelocity = [], PushSpin = [];
    /// <summary>Each table row's committed impulse, its total over the substep's passes after Push, within its own bound (L8 reads
    /// it).</summary>
    public float[] Impulse = [];
    /// <summary>Each table row's status after Relax (kernel contract <c>rowStatus</c>).</summary>
    public RowStatus[] Status = [];
    /// <summary>Each table row's start impulse in Push and Relax: a sweep row's warm impulse clamped to its current bound, 0 for a row
    /// with no warm match and for every exact row.</summary>
    public float[] StartImpulse = [];
    private float[] _relax = [], _postBounce = [], _kick = [], _earlier = [], _kickDemand = [], _share = [];
    /// <summary>Each sleeping row's retained impulse, committed again this substep (0 for every awake row).</summary>
    private float[] _held = [];
    private bool[] _warmActive = [], _relaxActive = [], _committed = [], _kicked = [], _kickMask = [];
    private BoxSide[] _warmSide = [], _relaxSide = [];
    private int[] _seeds = [], _kicks = [], _blockRows = [], _blockFirst = [];
    private readonly BudgetResolver _kickSplit = new();

    /// <summary>L5 and Push: partitions the table, warm-applies its rows and solves Push per island, recording every L6 call; leaves
    /// each body's Push velocity in <see cref="PushVelocity"/> and <see cref="PushSpin"/>. The partition comes first, because a stored
    /// island of <paramref name="resting"/> that wakes adds its rows to the table.</summary>
    public void Push(RowTable table, RowBodyTable bodies, float step, SolverDiagnostics diagnostics, RestingIslands? resting = null)
    {
        Islands.Partition(table, bodies, step, resting);
        diagnostics.RecordRows(table.Joined, table.Left);
        // The rows' arrays are indexed by row slot.
        var n = bodies.Count; var rows = table.SlotCount;
        Grow(ref _coldV, n); Grow(ref _coldW, n); Grow(ref _startV, n); Grow(ref _startW, n); Grow(ref _v, n); Grow(ref _w, n);
        Grow(ref PushVelocity, n); Grow(ref PushSpin, n);
        Grow(ref Impulse, rows); Grow(ref Status, rows); Grow(ref StartImpulse, rows); Grow(ref _relax, rows); Grow(ref _postBounce, rows);
        Grow(ref _warmActive, rows); Grow(ref _relaxActive, rows); Grow(ref _committed, rows); Grow(ref _warmSide, rows);
        Grow(ref _relaxSide, rows); Grow(ref _seeds, rows);
        Grow(ref _kick, rows); Grow(ref _earlier, rows); Grow(ref _kickDemand, rows); Grow(ref _kicked, rows); Grow(ref _kickMask, rows);
        Grow(ref _kicks, rows); Grow(ref _share, rows); Grow(ref _held, rows);
        Array.Clear(Impulse, 0, rows); Array.Clear(Status, 0, rows); Array.Clear(StartImpulse, 0, rows); Array.Clear(_relax, 0, rows);
        Array.Clear(_postBounce, 0, rows); Array.Clear(_warmActive, 0, rows); Array.Clear(_relaxActive, 0, rows);
        Array.Clear(_committed, 0, rows); Array.Clear(_warmSide, 0, rows); Array.Clear(_relaxSide, 0, rows); Array.Clear(_kick, 0, rows);
        Array.Clear(_share, 0, rows); Array.Clear(_held, 0, rows);
        for (var i = 0; i < n; i++)
        {
            _startV[i] = bodies.Velocity[i];
            _startW[i] = bodies.Spin[i];
            _coldV[i] = bodies.Velocity[i];
            _coldW[i] = bodies.Spin[i];
        }
        ApplyWarm(table, bodies);
        Array.Copy(_startV, PushVelocity, n); Array.Copy(_startW, PushSpin, n);
        SetState(_startV, _startW, StartImpulse, null, _warmActive, _warmSide);
        for (var island = 0; island < Islands.IslandCount; island++)
        {
            var bodySet = Islands.IslandBodies(island);
            var view = Islands.ViewOf(island);
            Islands.BuildView(table, bodies, bodySet, Islands.IslandRows(island), SolverPass.Push, step, view, _state);
            var result = _kernel.Solve(view, SolverPass.Push);
            diagnostics.RecordSolve(SolverPass.Push, view, result);
            for (var k = 0; k < bodySet.Length; k++)
            {
                var b = bodySet[k];
                PushVelocity[b] = result.Discarded ? _coldV[b] : _startV[b] + result.DeltaVelocity[k];
                PushSpin[b] = result.Discarded ? _coldW[b] : _startW[b] + result.DeltaSpin[k];
            }
        }
    }

    /// <summary>Relax; kick admission and bouncing rows; PostBounce per restitution group with its energy cap; the kick split per store
    /// on <paramref name="payers"/> and the Kick pass per group holding a kick row with its energy cap; Clamp 2 and the warm commit.
    /// Writes each body's committed velocity into <paramref name="bodies"/> and each row's committed impulse into
    /// <see cref="Impulse"/>.</summary>
    public void Finish(RowTable table, RowBodyTable bodies, float step, SolverDiagnostics diagnostics, LedgerPayers payers)
    {
        var n = bodies.Count;
        Array.Copy(_startV, _v, n); Array.Copy(_startW, _w, n);
        for (var island = 0; island < Islands.IslandCount; island++)
        {
            var bodySet = Islands.IslandBodies(island); var rowSet = Islands.IslandRows(island);
            // Relax starts where Push did, from the same velocities, impulses and activity, so only the targets differ.
            Islands.Retarget(table, island, SolverPass.Relax);
            var view = Islands.ViewOf(island);
            var result = _kernel.Solve(view, SolverPass.Relax);
            diagnostics.RecordSolve(SolverPass.Relax, view, result);
            for (var k = 0; k < rowSet.Length; k++) Status[rowSet[k]] = result.Status[k];
            if (result.Discarded)
            {
                for (var k = 0; k < bodySet.Length; k++)
                {
                    _v[bodySet[k]] = _coldV[bodySet[k]];
                    _w[bodySet[k]] = _coldW[bodySet[k]];
                }
                continue;
            }
            for (var k = 0; k < rowSet.Length; k++)
            {
                var r = rowSet[k];
                _relax[r] = result.Lambda[k]; _relaxActive[r] = result.FinalActive[k]; _relaxSide[r] = result.FinalSide[k];
                _committed[r] = true;
            }
            for (var k = 0; k < bodySet.Length; k++)
            {
                _v[bodySet[k]] = _startV[bodySet[k]] + result.DeltaVelocity[k];
                _w[bodySet[k]] = _startW[bodySet[k]] + result.DeltaSpin[k];
            }
        }
        var seeds = 0; var kicks = 0;
        foreach (var r in table.Rows)
        {
            if (table.Key[r].Family == RowFamily.ContactWorkRelease && table.PassMask[r] != RowPasses.None)
            {
                // L7's kick admission at the end of Relax: a release one of whose normal rows carried a positive Relax impulse is a
                // kick row and seeds a restitution group; any other expires, acting in no pass and charged nothing.
                if (!AdmitKick(table, r)) { table.PassMask[r] = RowPasses.None; continue; }
                _kicks[kicks++] = r; _seeds[seeds++] = r;
                continue;
            }
            if (!Bounces(table, r)) continue;
            table.TargetPostBounce[r] = table.Restitution[r] * table.Approach[r];
            _seeds[seeds++] = r;
        }
        if (kicks > 0) WeighPatchShares(table);
        if (seeds > 0)
        {
            Groups.Form(table, bodies, _seeds.AsSpan(0, seeds));
            for (var group = 0; group < Groups.GroupCount; group++) PostBounce(table, bodies, group, step, diagnostics);
        }
        if (kicks > 0) Kick(table, bodies, step, diagnostics, payers, kicks);
        for (var i = 0; i < n; i++)
        {
            bodies.Velocity[i] = WorkshopConstraintSolver.Clamped(_v[i], WorkshopConstraintSolver.SpeedClamp);
            bodies.Spin[i] = WorkshopConstraintSolver.Clamped(_w[i], WorkshopConstraintSolver.SpinClamp);
        }
        foreach (var r in table.Rows) Impulse[r] = WithinBound(table, r, _relax[r] + _postBounce[r] + _kick[r] + _held[r]);
        KeepImpulses(table);
    }

    /// <summary>Row <paramref name="r"/>'s summed impulse within the row's own bound. Each pass keeps its part inside what the passes
    /// before it left, so the sum can pass the bound only by the rounding of the addition. A <c>Coulomb</c> row's bound is its normal
    /// rows' impulses, not a limit of its own.</summary>
    private static float WithinBound(RowTable table, int r, float impulse) => table.Bound[r] == RowBoundKind.Coulomb ? impulse
        : Math.Clamp(impulse, MathF.Min(0f, table.Lower[r]), MathF.Max(0f, table.Upper[r]));

    /// <summary>A contact normal row bounces (Physics Core §5.6 item 4) when it carried a positive Relax impulse, its pair restitution
    /// is positive and its approach speed exceeds its pair's bounce threshold.</summary>
    private bool Bounces(RowTable table, int r) =>
        table.Key[r].Family == RowFamily.ContactNormal && _relax[r] > 0f && table.Restitution[r] > 0f &&
        table.Approach[r] > table.BounceThreshold[r];

    /// <summary>L7's kick admission of release row <paramref name="r"/> at the end of Relax (Multi-Domain §1, contact work): it is
    /// admitted when any normal row it lists, a normal row between its owner and its target, carried a positive Relax impulse. Each
    /// listed row's share becomes its part of their Relax impulses, and the release's Jacobian the share-weighted sum of their
    /// Jacobians, divided by the length of its translation (the share-weighted mean normal's), so the kick acts only on the loaded rows,
    /// split in proportion to their normal impulses, and its target speed is the speed along that mean normal (loaded normals that
    /// differ would otherwise shorten the sum and launch the target faster than its target speed). False when none is loaded: the
    /// release expires.</summary>
    private bool AdmitKick(RowTable table, int r)
    {
        var start = table.NormalStart[r]; var end = start + table.NormalCount[r];
        var total = 0f;
        for (var i = start; i < end; i++) total += MathF.Max(0f, _relax[table.NormalRows[i]]);
        if (!(total > 0f)) return false;
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            table.EntryTranslation[e] = Vector3.Zero;
            table.EntryAngular[e] = Vector3.Zero;
        }
        for (var i = start; i < end; i++)
        {
            var normal = table.NormalRows[i];
            var portion = MathF.Max(0f, _relax[normal]) / total;
            table.NormalShare[i] = portion;
            _share[normal] = portion;
            if (portion == 0f) continue;
            for (var e = table.EntryStart[normal]; e < table.EntryStart[normal] + table.EntryCount[normal]; e++)
                AddToEntry(table, r, table.EntryBody[e], portion * table.EntryTranslation[e], portion * table.EntryAngular[e]);
        }
        var length = table.EntryTranslation[table.EntryStart[r]].Length();
        if (length > 0f && length != 1f)
            for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
            {
                table.EntryTranslation[e] /= length;
                table.EntryAngular[e] /= length;
            }
        return true;
    }

    /// <summary>Adds a term to row <paramref name="r"/>'s entry for <paramref name="body"/>; a release joins the same bodies as every
    /// normal row it lists, so the entry exists.</summary>
    private static void AddToEntry(RowTable table, int r, uint body, Vector3 translation, Vector3 angular)
    {
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            if (table.EntryBody[e] != body) continue;
            table.EntryTranslation[e] += translation;
            table.EntryAngular[e] += angular;
            return;
        }
        throw new InvalidOperationException($"Release row {r} lists a normal row acting on body {body}, which the release does not join.");
    }

    /// <summary>Each <c>Coulomb</c> row naming an admitted release counts it by its patch's share of the kick, the summed shares of the
    /// patch's own normal rows (Physics Core §5.6 item 1); an expired release's share is 0.</summary>
    private void WeighPatchShares(RowTable table)
    {
        foreach (var r in table.Rows)
        {
            if (table.Bound[r] != RowBoundKind.Coulomb) continue;
            var start = table.NormalStart[r]; var end = start + table.NormalCount[r];
            var share = 0f;
            for (var i = start; i < end; i++)
                if (table.Key[table.NormalRows[i]].Family == RowFamily.ContactNormal) share += _share[table.NormalRows[i]];
            for (var i = start; i < end; i++)
                if (table.Key[table.NormalRows[i]].Family == RowFamily.ContactWorkRelease) table.NormalShare[i] = share;
        }
    }

    /// <summary>The kick split and the Kick pass (Physics Core §5.6 item 5): each admitted kick row's demand is v_t times its uncapped
    /// impulse m_eff·max(0, v_t − v_bounce), m_eff its own (share-weighted) row's and v_bounce its loaded rows' share-weighted bounce
    /// e·v_approach (0 for a row that did not bounce); the stores
    /// split their balances by demand; then each restitution group holding a kick row is solved once from its committed PostBounce
    /// velocities, the kicked manifolds' friction and rolling rows admitted and every other <c>Coulomb</c> row masked, every box row
    /// keeping only the bound its earlier passes left, and capped at its kinetic energy at the pass's start plus the pass's work.</summary>
    private void Kick(RowTable table, RowBodyTable bodies, float step, SolverDiagnostics diagnostics, LedgerPayers payers, int kicks)
    {
        for (var i = 0; i < kicks; i++)
        {
            var r = _kicks[i];
            var bounce = 0f;
            for (var k = table.NormalStart[r]; k < table.NormalStart[r] + table.NormalCount[r]; k++)
            {
                var normal = table.NormalRows[k];
                if (Bounces(table, normal)) bounce += table.NormalShare[k] * table.Restitution[normal] * table.Approach[normal];
            }
            var target = table.TargetKick[r];
            _kickDemand[i] = target * EffectiveMass(table, bodies, r) * MathF.Max(0f, target - bounce);
        }
        _kickSplit.ResolveKicks(table, payers, _kicks.AsSpan(0, kicks), _kickDemand.AsSpan(0, kicks));
        Array.Clear(_kicked, 0, table.SlotCount);
        for (var i = 0; i < kicks; i++)
        {
            var r = _kicks[i];
            if (table.PassMask[r] == RowPasses.None) continue;
            for (var k = table.NormalStart[r]; k < table.NormalStart[r] + table.NormalCount[r]; k++)
                if (table.NormalShare[k] > 0f) _kicked[table.NormalRows[k]] = true;
        }
        foreach (var r in table.Rows)
        {
            _earlier[r] = _relax[r] + _postBounce[r];
            var kickedManifold = false;
            for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++) kickedManifold |= _kicked[table.NormalRows[i]];
            _kickMask[r] = table.Bound[r] == RowBoundKind.Coulomb && !kickedManifold;
        }
        for (var group = 0; group < Groups.GroupCount; group++)
        {
            var holds = false;
            foreach (var r in Groups.GroupRows(group))
                holds |= table.Key[r].Family == RowFamily.ContactWorkRelease && table.PassMask[r] != RowPasses.None;
            if (holds) KickGroup(table, bodies, group, step, diagnostics);
        }
        SplitSharedKicks(table, kicks);
    }

    /// <summary>Admitted kick rows on one owner–target pair in one substep (two works on one owner naming the same target) share one
    /// kick, split between them in proportion to their caps λ_cap (Multi-Domain §1, contact work): a declared, order-free split, where
    /// the solve would leave their redundant rows' impulses to its rank order. Rows on one owner–target pair list the same normal rows
    /// and carry the same Jacobian, so the split leaves every velocity as solved, and each row is charged its share; kicks from
    /// different owners on one target list different normal rows and keep their own impulses. Rerunning it from a later member of a set
    /// gives that member and the rest the same shares, so every set is split once whichever member reaches it first.</summary>
    private void SplitSharedKicks(RowTable table, int kicks)
    {
        for (var i = 0; i < kicks; i++)
        {
            var r = _kicks[i];
            if (table.PassMask[r] == RowPasses.None) continue;
            float total = _kick[r], caps = table.ImpulseCap[r];
            var shared = false;
            for (var j = i + 1; j < kicks; j++)
            {
                var q = _kicks[j];
                if (table.PassMask[q] == RowPasses.None || !SamePair(table, r, q)) continue;
                total += _kick[q]; caps += table.ImpulseCap[q]; shared = true;
            }
            if (!shared || !(caps > 0f)) continue;
            _kick[r] = total * (table.ImpulseCap[r] / caps);
            for (var j = i + 1; j < kicks; j++)
            {
                var q = _kicks[j];
                if (table.PassMask[q] != RowPasses.None && SamePair(table, r, q)) _kick[q] = total * (table.ImpulseCap[q] / caps);
            }
        }
    }

    /// <summary>True when release rows <paramref name="r"/> and <paramref name="q"/> belong to the same owner–target pair: they list the
    /// same contact normal rows, every normal row between the two bodies (a static owner adds no row entry, so the entries alone cannot
    /// tell two owners apart).</summary>
    private static bool SamePair(RowTable table, int r, int q)
    {
        if (table.NormalCount[r] != table.NormalCount[q]) return false;
        for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++)
        {
            var found = false;
            for (var j = table.NormalStart[q]; j < table.NormalStart[q] + table.NormalCount[q]; j++) found |= table.NormalRows[j] == table.NormalRows[i];
            if (!found) return false;
        }
        return true;
    }

    private void KickGroup(RowTable table, RowBodyTable bodies, int group, float step, SolverDiagnostics diagnostics)
    {
        var bodySet = Groups.GroupBodies(group); var rowSet = Groups.GroupRows(group);
        SetState(_v, _w, null, _earlier, _relaxActive, _relaxSide);
        _state.Masked = _kickMask;
        Islands.BuildView(table, bodies, bodySet, rowSet, SolverPass.Kick, step, _view, _state);
        var result = _kernel.Solve(_view, SolverPass.Kick);
        diagnostics.RecordSolve(SolverPass.Kick, _view, result);
        if (result.Discarded) return;
        float start = 0f, k1 = 0f, k2 = 0f;
        for (var k = 0; k < bodySet.Length; k++)
        {
            var i = bodySet[k];
            Vector3 dv = result.DeltaVelocity[k], dw = result.DeltaSpin[k];
            start += bodies.Kinetic(i, _v[i], _w[i]);
            k1 += Vector3.Dot(_v[i], dv) / bodies.InverseMass[i] + bodies.Rotational(i, _w[i], dw);
            k2 += bodies.Kinetic(i, dv, dw);
        }
        float w1 = 0f, w2 = 0f;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (table.Bound[r] != RowBoundKind.BudgetResolved) continue;
            var speed = _view.RowVelocity(k, _view.Velocity, _view.Spin);
            var change = _view.RowVelocity(k, result.DeltaVelocity, result.DeltaSpin);
            w1 += _earlier[r] * change + result.Lambda[k] * speed;
            w2 += result.Lambda[k] * change;
        }
        var s = EnergyCap.Scale(start, k1, k2, start, w1, w2);
        for (var k = 0; k < bodySet.Length; k++)
        {
            _v[bodySet[k]] += s * result.DeltaVelocity[k];
            _w[bodySet[k]] += s * result.DeltaSpin[k];
        }
        for (var k = 0; k < rowSet.Length; k++) _kick[rowSet[k]] = s * result.Lambda[k];
    }

    /// <summary>A row's effective mass 1/K, K = Σ J M⁻¹ Jᵀ over its entries.</summary>
    private static float EffectiveMass(RowTable table, RowBodyTable bodies, int r)
    {
        var mobility = 0f;
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            var i = bodies.IndexOf(table.EntryBody[e]);
            mobility += table.EntryTranslation[e].LengthSquared() * bodies.InverseMass[i] +
                Vector3.Dot(table.EntryAngular[e], bodies.InverseInertia(i, table.EntryAngular[e]));
        }
        return mobility > 0f ? 1f / mobility : 0f;
    }

    /// <summary>One restitution group's PostBounce pass from the Relax velocities, then L7's restitution energy cap: the group's kinetic
    /// energy is held to max(E_relaxed, E_start + W_Relax) + W_PostBounce by the largest factor s ∈ [0, 1] on the pass's velocity
    /// change and impulse increments, E_start its kinetic energy at the substep's start before the loads plus its gravity work over the
    /// substep's displacement (<see cref="RowBodyTable.GravityWork"/>), so its mechanical energy never rises across a bounce, and W the
    /// change of its budgeted rows' charge λ·J·v over each pass (Physics Core §5.6 item 4).</summary>
    private void PostBounce(RowTable table, RowBodyTable bodies, int group, float step, SolverDiagnostics diagnostics)
    {
        var bodySet = Groups.GroupBodies(group); var rowSet = Groups.GroupRows(group);
        SetState(_v, _w, null, _relax, _relaxActive, _relaxSide);
        Islands.BuildView(table, bodies, bodySet, rowSet, SolverPass.PostBounce, step, _view, _state);
        var result = _kernel.Solve(_view, SolverPass.PostBounce);
        diagnostics.RecordSolve(SolverPass.PostBounce, _view, result);
        if (result.Discarded) return;
        float relaxed = 0f, start = 0f, k1 = 0f, k2 = 0f;
        for (var k = 0; k < bodySet.Length; k++)
        {
            var i = bodySet[k];
            Vector3 dv = result.DeltaVelocity[k], dw = result.DeltaSpin[k];
            relaxed += bodies.Kinetic(i, _v[i], _w[i]);
            start += bodies.Kinetic(i, bodies.StartVelocity[i], bodies.StartSpin[i]) + bodies.GravityWork[i];
            k1 += Vector3.Dot(_v[i], dv) / bodies.InverseMass[i] + bodies.Rotational(i, _w[i], dw);
            k2 += bodies.Kinetic(i, dv, dw);
        }
        float relaxWork = 0f, w1 = 0f, w2 = 0f;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (table.Bound[r] != RowBoundKind.BudgetResolved) continue;
            var speed = _view.RowVelocity(k, _view.Velocity, _view.Spin);
            var change = _view.RowVelocity(k, result.DeltaVelocity, result.DeltaSpin);
            relaxWork += _relax[r] * speed;
            w1 += _relax[r] * change + result.Lambda[k] * speed;
            w2 += result.Lambda[k] * change;
        }
        var s = EnergyCap.Scale(relaxed, k1, k2, MathF.Max(relaxed, start + relaxWork), w1, w2);
        for (var k = 0; k < bodySet.Length; k++)
        {
            _v[bodySet[k]] += s * result.DeltaVelocity[k];
            _w[bodySet[k]] += s * result.DeltaSpin[k];
        }
        for (var k = 0; k < rowSet.Length; k++) _postBounce[rowSet[k]] = s * result.Lambda[k];
    }

    private void SetState(Vector3[] velocity, Vector3[] spin, float[]? start, float[]? earlier, bool[] active, BoxSide[] side)
    {
        _state.Velocity = velocity; _state.Spin = spin; _state.StartImpulse = start; _state.EarlierImpulse = earlier;
        _state.Active = active; _state.Side = side; _state.Masked = null;
    }

    /// <summary>Warm application (Physics Core §5.5 row laws), in the canonical row order: exact rows, <c>Declared</c> rows among them,
    /// take their previous activity and side; each <c>Coulomb</c> block the impulses of the previous block its pair and patch normal
    /// match, scaled into the ball of its coefficient times that block's committed normal total, applied to the start velocity. A
    /// sleeping row applies nothing: it holds its warm impulse (an exact row its committed λ) with its activity and side, to commit
    /// again.</summary>
    private void ApplyWarm(RowTable table, RowBodyTable bodies)
    {
        IndexBlocks(table);
        for (var o = 0; o < table.RowCount; o++)
        {
            var r = table.Order[o];
            if (table.Bound[r] == RowBoundKind.Coulomb)
            {
                if (_blockFirst[table.CoulombBlock[r]] == r) WarmBlock(table, bodies, r);
                continue;
            }
            ref readonly var warm = ref table.Warm[r];
            if (!warm.Kept) continue;
            _warmActive[r] = warm.Active;
            _warmSide[r] = warm.Side;
            if (!Islands.RowAsleep[r]) continue;
            _held[r] = warm.Impulse.X;
            _relaxActive[r] = warm.Active;
            _relaxSide[r] = warm.Side;
            _committed[r] = true;
        }
    }

    /// <summary>Warm-applies the <c>Coulomb</c> block whose first row in canonical order is <paramref name="r"/>.</summary>
    private void WarmBlock(RowTable table, RowBodyTable bodies, int r)
    {
        var rows = _blockRows.AsSpan(table.CoulombBlock[r] * RowTable.BlockRows, RowTable.BlockRows);
        var head = table.MatchBlock(rows[0]);
        if (head < 0) return;
        var warm = table.Warm[head];
        var radius = table.Coefficient[r] * MathF.Max(0f, warm.NormalTotal);
        var squared = 0f;
        for (var k = 0; k < rows.Length; k++) if (rows[k] >= 0) squared += Square(warm.Impulse[k]);
        var length = MathF.Sqrt(squared);
        var scale = length > radius ? radius / length : 1f;
        for (var k = 0; k < rows.Length; k++)
        {
            var row = rows[k];
            if (row < 0) continue;
            var impulse = warm.Impulse[k] * scale;
            if (Islands.RowAsleep[row]) { _held[row] = impulse; _committed[row] = true; continue; }
            StartImpulse[row] = impulse;
            Apply(table, bodies, row, impulse);
        }
    }

    /// <summary>Indexes each <c>Coulomb</c> block's rows by their row index within the block, its head first, and names its first row in
    /// canonical order, which may be another than its head.</summary>
    private void IndexBlocks(RowTable table)
    {
        var blocks = 0;
        foreach (var r in table.Rows) if (table.Bound[r] == RowBoundKind.Coulomb) blocks = Math.Max(blocks, table.CoulombBlock[r] + 1);
        Grow(ref _blockRows, blocks * RowTable.BlockRows); Grow(ref _blockFirst, blocks);
        Array.Fill(_blockRows, -1, 0, blocks * RowTable.BlockRows);
        Array.Fill(_blockFirst, -1, 0, blocks);
        for (var o = 0; o < table.RowCount; o++)
        {
            var r = table.Order[o];
            if (table.Bound[r] != RowBoundKind.Coulomb) continue;
            var block = table.CoulombBlock[r];
            _blockRows[block * RowTable.BlockRows + table.Key[r].RowIndex] = r;
            if (_blockFirst[block] < 0) _blockFirst[block] = r;
        }
    }

    /// <summary>The warm commit (L8), into the rows' slots: every committed row's total impulse for the next substep, an exact row with
    /// its Relax activity and side, a <c>Coulomb</c> block, on its head, with its rows' impulses and its normal rows' committed total.
    /// A row that committed nothing keeps nothing.</summary>
    private void KeepImpulses(RowTable table)
    {
        for (var o = 0; o < table.RowCount; o++)
        {
            var r = table.Order[o];
            if (table.Bound[r] != RowBoundKind.Coulomb)
                table.Warm[r] = _committed[r] ? new(true, _relaxActive[r], _relaxSide[r], new(Impulse[r], 0f, 0f), 0f, default, o) : default;
            else if (_blockFirst[table.CoulombBlock[r]] == r)
                KeepBlock(table, r, o);
        }
        table.EndSubstep();
    }

    /// <summary>Keeps the <c>Coulomb</c> block whose first row in canonical order is <paramref name="r"/>, at place
    /// <paramref name="place"/>.</summary>
    private void KeepBlock(RowTable table, int r, int place)
    {
        var rows = _blockRows.AsSpan(table.CoulombBlock[r] * RowTable.BlockRows, RowTable.BlockRows);
        if (!_committed[r]) { table.Warm[rows[0]] = default; return; }
        var impulse = Vector3.Zero;
        for (var k = 0; k < rows.Length; k++) if (rows[k] >= 0) impulse[k] = Impulse[rows[k]];
        var normal = 0f;
        for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++)
            normal += table.NormalShare[i] * Impulse[table.NormalRows[i]];
        table.Warm[rows[0]] = new(true, false, default, impulse, normal, table.PatchNormal[r], place);
    }

    /// <summary>Applies impulse <paramref name="impulse"/> along row <paramref name="r"/> to the start velocity.</summary>
    private void Apply(RowTable table, RowBodyTable bodies, int r, float impulse)
    {
        if (impulse == 0f) return;
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            var i = bodies.IndexOf(table.EntryBody[e]);
            _startV[i] += table.EntryTranslation[e] * (impulse * bodies.InverseMass[i]);
            _startW[i] += bodies.InverseInertia(i, table.EntryAngular[e] * impulse);
        }
    }

    private static float Square(float x) => x * x;

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
}
