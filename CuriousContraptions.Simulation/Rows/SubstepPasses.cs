using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>S's pass orchestration of one substep (Physics Core §4 steps 4–7, §5.5 row laws, §5.6): after L4 has written the row
/// table and the body table (velocities after the L2S loads), <see cref="Push"/> runs L5 and Push, and <see cref="Finish"/>, after L7
/// has integrated positions with the Push velocities, runs Relax, the restitution groups' PostBounce with the L7 energy cap, Clamp 2
/// and the warm commit. It is driven by built tables through the solver kernel test interface and by the step scheduler alike.
/// <list type="bullet">
/// <item>Warm application before Push: an exact row (<c>Declared</c> rows among them) takes its previous activity and bound side and no
/// impulse, in Push those Push ended with and in Relax those Relax ended with, because the passes differ in their targets and so in
/// the rows that carry load; each <c>Coulomb</c> block (friction patches and rolling rows, by their pair and a matching patch normal) is warm-applied
/// with its accumulated impulses clamped to its coefficient times the previous substep's committed normal total, into the velocity
/// both Push and Relax start from.</item>
/// <item>Push solves each island from that velocity; where a <c>Coulomb</c> block's contact presses nothing in it and is open when the
/// substep ends, the contact has let go, the block's impulses leave Push's start velocity, and Push is solved again from there. Its
/// velocities only move positions (L7 integrates them) and are then discarded.</item>
/// <item>Relax solves each island's totals from the substep-start velocity after the loads, re-applying the same warm impulses, so
/// Push's impulses are never counted again.</item>
/// <item>A contact normal row bounces when it carried a positive Relax impulse, its pair restitution is positive and its approach speed
/// (measured before the substep's loads) exceeds its pair's bounce threshold; its PostBounce target is e·v_approach. L7 forms the
/// restitution groups those rows seed, solves one PostBounce pass per group from the Relax velocities (a box row keeping only the bound
/// Relax left) and caps each group's kinetic energy at max(E_relaxed, E_start + W_Relax) + W_PostBounce, E_start its kinetic energy
/// before the substep's loads plus its gravity work over the substep's displacement, scaling the pass's velocity change and impulse
/// increments by one factor.</item>
/// <item>Clamp 2 then bounds every body's speed and spin; the committed impulse of a row is its total over the passes after Push, and
/// the warm state of the next substep is committed from it (an exact row's activity and side from Push and from Relax, a <c>Coulomb</c> row's impulse
/// without the Kick pass). A discarded pass commits nothing for its rows, which start cold, and its island's bodies keep their
/// velocities from before the warm impulses were applied, so no impulse that no row records moves them.</item>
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

    /// <summary>A Kick pass's first solve while the second runs: each view row's impulse and each view body's velocity change.</summary>
    private float[] _firstKick = [];
    private Vector3[] _firstV = [], _firstW = [];
    private Vector3[] _coldV = [], _coldW = [], _startV = [], _startW = [], _v = [], _w = [];
    /// <summary>Each body's Push velocity and spin (body-table index), which L7 integrates positions with.</summary>
    public Vector3[] PushVelocity = [], PushSpin = [];
    /// <summary>Each table row's committed impulse, its total over the substep's passes after Push, within its own bound (L8 reads
    /// it).</summary>
    public float[] Impulse = [];
    /// <summary>Each release row's charge (J), its <see cref="ReleaseWork"/> in the Kick pass and its part of what the rows without a
    /// payer did there; 0 for every other row. L8's charge reads it.</summary>
    public float[] ReleaseWorks = [];
    /// <summary>Each table row's status after Relax (kernel contract <c>rowStatus</c>).</summary>
    public RowStatus[] Status = [];
    /// <summary>Each table row's start impulse in Push and Relax: a sweep row's warm impulse clamped to its current bound, 0 for a row
    /// with no warm match and for every exact row.</summary>
    public float[] StartImpulse = [];
    private float[] _relax = [], _postBounce = [], _kick = [], _earlier = [], _kickMass = [], _kickSpeed = [], _share = [];
    /// <summary>Each sleeping row's retained impulse, committed again this substep (0 for every awake row).</summary>
    private float[] _held = [];
    /// <summary>Each exact row's activity and side: those Relax starts with and ends with, and those Push starts with, which its result
    /// replaces.</summary>
    private bool[] _warmActive = [], _relaxActive = [], _pushActive = [];
    private BoxSide[] _warmSide = [], _relaxSide = [], _pushSide = [];
    private bool[] _committed = [];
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
        Grow(ref _firstV, n); Grow(ref _firstW, n); Grow(ref _firstKick, rows);
        Grow(ref _coldV, n); Grow(ref _coldW, n); Grow(ref _startV, n); Grow(ref _startW, n); Grow(ref _v, n); Grow(ref _w, n);
        Grow(ref PushVelocity, n); Grow(ref PushSpin, n);
        Grow(ref Impulse, rows); Grow(ref Status, rows); Grow(ref StartImpulse, rows); Grow(ref _relax, rows); Grow(ref _postBounce, rows);
        Grow(ref _warmActive, rows); Grow(ref _relaxActive, rows); Grow(ref _committed, rows); Grow(ref _warmSide, rows);
        Grow(ref _relaxSide, rows); Grow(ref _seeds, rows);
        Grow(ref _kick, rows); Grow(ref _earlier, rows); Grow(ref _kickMass, rows); Grow(ref _kickSpeed, rows);
        Grow(ref _kicks, rows); Grow(ref _share, rows); Grow(ref _held, rows);
        Grow(ref ReleaseWorks, rows); Grow(ref _pushActive, rows); Grow(ref _pushSide, rows);
        Array.Clear(_pushActive, 0, rows); Array.Clear(_pushSide, 0, rows);
        Array.Clear(ReleaseWorks, 0, rows); Array.Clear(Impulse, 0, rows); Array.Clear(Status, 0, rows); Array.Clear(StartImpulse, 0, rows); Array.Clear(_relax, 0, rows);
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
        SetState(_startV, _startW, StartImpulse, null, _pushActive, _pushSide);
        for (var island = 0; island < Islands.IslandCount; island++)
        {
            var bodySet = Islands.IslandBodies(island); var rowSet = Islands.IslandRows(island);
            var view = Islands.ViewOf(island);
            Islands.BuildView(table, bodies, bodySet, rowSet, SolverPass.Push, step, view, _state);
            var result = _kernel.Solve(view, SolverPass.Push);
            if (!result.Discarded && LetGo(view, result)) result = _kernel.Solve(view, SolverPass.Push);
            diagnostics.RecordSolve(SolverPass.Push, view, result);
            for (var k = 0; k < rowSet.Length; k++) (_pushActive[rowSet[k]], _pushSide[rowSet[k]]) = (result.FinalActive[k], result.FinalSide[k]);
            for (var k = 0; k < bodySet.Length; k++)
            {
                var b = bodySet[k];
                PushVelocity[b] = result.Discarded ? _coldV[b] : view.Velocity[k] + result.DeltaVelocity[k];
                PushSpin[b] = result.Discarded ? _coldW[b] : view.Spin[k] + result.DeltaSpin[k];
            }
        }
    }

    /// <summary>Takes the warm impulse of every <c>Coulomb</c> block out of Push's start whose contact presses nothing in Push and is open
    /// when the substep ends: a contact that has let go does not rub. Push solves no <c>Coulomb</c> row, so nothing else would take the impulse back before it moved the
    /// bodies. Only the view changes: a contact that Push lifts may press in Relax, whose sweep bounds the impulse by that load. Says
    /// whether there was one, and Push then starts again.</summary>
    private bool LetGo(RowView view, KernelResult push)
    {
        var letGo = false;
        for (var b = 0; b < view.BodyCount; b++) (_v[b], _w[b]) = (view.Velocity[b] + push.DeltaVelocity[b], view.Spin[b] + push.DeltaSpin[b]);
        for (var k = 0; k < view.RowCount; k++)
        {
            if (view.Bound[k] != RowBoundKind.Coulomb || view.StartImpulse[k] == 0f || Touches(view, push, k)) continue;
            IslandKernel.Apply(view, k, -view.StartImpulse[k], view.Velocity, view.Spin);
            view.StartImpulse[k] = 0f;
            letGo = true;
        }
        return letGo;
    }

    /// <summary>Whether a normal row that bounds <c>Coulomb</c> row <paramref name="k"/> carries an impulse in Push or is not open when
    /// the substep ends. In a heap with more contacts than it needs, some carry nothing although they lie closed.</summary>
    private bool Touches(RowView view, KernelResult push, int k)
    {
        for (var i = view.NormalStart[k]; i < view.NormalStart[k] + view.NormalCount[k]; i++)
        {
            var normal = view.NormalRows[i];
            if (push.Lambda[normal] > 0f || view.Error[normal] + view.Step * view.RowVelocity(normal, _v, _w) <= 0f) return true;
        }
        return false;
    }

    /// <summary>Relax; kick admission and bouncing rows; PostBounce per restitution group with its energy cap; the kick split per store
    /// on <paramref name="payers"/> and the Kick pass per group holding a kick row with its payment limit; Clamp 2 and the warm commit.
    /// Writes each body's committed velocity into <paramref name="bodies"/> and each row's committed impulse into
    /// <see cref="Impulse"/>.</summary>
    public void Finish(RowTable table, RowBodyTable bodies, float step, SolverDiagnostics diagnostics, LedgerPayers payers)
    {
        var n = bodies.Count;
        Array.Copy(_startV, _v, n); Array.Copy(_startW, _w, n);
        SetState(_startV, _startW, StartImpulse, null, _warmActive, _warmSide);
        for (var island = 0; island < Islands.IslandCount; island++)
        {
            var bodySet = Islands.IslandBodies(island); var rowSet = Islands.IslandRows(island);
            // Relax solves the same rows as Push, from the start velocities and impulses before Push let any contact go.
            Islands.Restart(table, island, SolverPass.Relax, _state);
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
            if (BudgetResolver.IsRelease(table, r) && table.PassMask[r] != RowPasses.None)
            {
                // L7's kick admission at the end of Relax: a contact release one of whose normal rows carried a positive Relax impulse is
                // a kick row and seeds a restitution group; any other expires, acting in no pass and charged nothing. A chamber release
                // was admitted with its request and always is one.
                if (table.Key[r].Family == RowFamily.ContactWorkRelease && !AdmitKick(table, r))
                {
                    table.PassMask[r] = RowPasses.None;
                    continue;
                }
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

    /// <summary>The kick split and the Kick pass (Physics Core §5.6 item 5): each admitted kick row's demand is the work of bringing its own
    /// (share-weighted) row from its speed after the bounce to its target (<see cref="ReleaseWork.ToReach"/>); the stores split their
    /// balances by demand (<see cref="BudgetResolver.ResolveKicks"/>); then each restitution group
    /// holding a kick row is solved from its committed PostBounce velocities, its friction and rolling rows gripping by what the kick
    /// itself presses, every box row keeping only the bound its earlier passes left, and given what its releases can pay
    /// (<see cref="KickGroup"/>).</summary>
    private void Kick(RowTable table, RowBodyTable bodies, float step, SolverDiagnostics diagnostics, LedgerPayers payers, int kicks)
    {
        for (var i = 0; i < kicks; i++)
        {
            _kickMass[i] = BudgetResolver.EffectiveMass(table, bodies, _kicks[i]);
            _kickSpeed[i] = BudgetResolver.RowSpeed(table, bodies, _v, _w, _kicks[i]);
        }
        _kickSplit.ResolveKicks(table, payers, _kicks.AsSpan(0, kicks), _kickMass.AsSpan(0, kicks), _kickSpeed.AsSpan(0, kicks));
        foreach (var r in table.Rows) _earlier[r] = _relax[r] + _postBounce[r];
        for (var group = 0; group < Groups.GroupCount; group++)
        {
            var holds = false;
            foreach (var r in Groups.GroupRows(group))
                holds |= BudgetResolver.IsRelease(table, r) && table.PassMask[r] != RowPasses.None;
            if (holds) KickGroup(table, bodies, group, step, diagnostics, kicks);
        }
    }

    /// <summary>Admitted kick rows on one owner–target pair in one substep (two works on one owner naming the same target) share one
    /// kick, split between them in proportion to their balance shares (Multi-Domain §1, contact work), so they pay for it in the
    /// proportion they can: a declared, order-free split, where the solve would leave their redundant rows' impulses to its rank order.
    /// Rows on one owner–target pair list the same normal rows and carry the same Jacobian, so the split leaves every velocity as
    /// solved, and each row is charged its share; kicks from different owners on one target list different normal rows and keep their own
    /// impulses. Rerunning it from a later member of a set, or for a later group, gives that member and the rest the same shares.</summary>
    private void SplitSharedKicks(RowTable table, int kicks)
    {
        for (var i = 0; i < kicks; i++)
        {
            var r = _kicks[i];
            if (table.PassMask[r] == RowPasses.None) continue;
            float total = _kick[r], offered = table.BalanceShare[r];
            var shared = false;
            for (var j = i + 1; j < kicks; j++)
            {
                var q = _kicks[j];
                if (table.PassMask[q] == RowPasses.None || !SamePair(table, r, q)) continue;
                total += _kick[q]; offered += table.BalanceShare[q]; shared = true;
            }
            if (!shared || !(offered > 0f)) continue;
            _kick[r] = total * (table.BalanceShare[r] / offered);
            for (var j = i + 1; j < kicks; j++)
            {
                var q = _kicks[j];
                if (table.PassMask[q] != RowPasses.None && SamePair(table, r, q)) _kick[q] = total * (table.BalanceShare[q] / offered);
            }
        }
    }

    /// <summary>True when release rows <paramref name="r"/> and <paramref name="q"/> belong to the same owner–target pair: they list the
    /// same contact normal rows, every normal row between the two bodies (a static owner adds no row entry, so the entries alone cannot
    /// tell two owners apart).</summary>
    private static bool SamePair(RowTable table, int r, int q)
    {
        if (table.NormalCount[r] == 0 || table.NormalCount[r] != table.NormalCount[q]) return false;
        for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++)
        {
            var found = false;
            for (var j = table.NormalStart[q]; j < table.NormalStart[q] + table.NormalCount[q]; j++) found |= table.NormalRows[j] == table.NormalRows[i];
            if (!found) return false;
        }
        return true;
    }

    /// <summary>One group's Kick pass (Physics Core §5.6 item 5). Its releases pay for all it gives (Multi-Domain §1, release work): each
    /// its own push's work, and together, in proportion to their balance shares, the passive work P, the sum of what the rows without a
    /// payer (contacts, limits, ropes) did, where that is a gain. The first solve gives each release at most the push its share buys on a
    /// free row. One factor s ∈ [0, 1] scales a pass to the largest part every balance share pays (<see cref="Payable"/>). A release's
    /// share and that push need not agree: a slope, grip or a joint that holds the row leaves some of the share unspent short of the
    /// target, and a second release on the same bodies makes the row faster than its share can pay for. The group is then solved once
    /// more, each such release with the push its share pays for (<see cref="FitPushes"/>), and scaled alike; of the two the one the
    /// stores pay more for stands. A pass in which no release pushes has no payer and gives nothing.</summary>
    private void KickGroup(RowTable table, RowBodyTable bodies, int group, float step, SolverDiagnostics diagnostics, int kicks)
    {
        var bodySet = Groups.GroupBodies(group); var rowSet = Groups.GroupRows(group);
        SetState(_v, _w, null, _earlier, _relaxActive, _relaxSide);
        Islands.BuildView(table, bodies, bodySet, rowSet, SolverPass.Kick, step, _view, _state);
        for (var k = 0; k < rowSet.Length; k++)
            if (BudgetResolver.IsRelease(table, rowSet[k])) _view.Upper[k] /= ReleaseWork.HeldPush;
        var (result, pass) = SolveKicks(table, rowSet, diagnostics, kicks);
        if (FitPushes(table, bodies, rowSet, result, pass))
        {
            // What the first solve pays when scaled, kept while the kernel's one result holds the second.
            for (var k = 0; k < rowSet.Length; k++) _firstKick[k] = _kick[rowSet[k]];
            result.DeltaVelocity.AsSpan(0, bodySet.Length).CopyTo(_firstV);
            result.DeltaSpin.AsSpan(0, bodySet.Length).CopyTo(_firstW);
            (result, var second) = SolveKicks(table, rowSet, diagnostics, kicks);
            if (second.Paid > pass.Paid) pass = second;
            else
            {
                for (var k = 0; k < rowSet.Length; k++) _kick[rowSet[k]] = _firstKick[k];
                _firstV.AsSpan(0, bodySet.Length).CopyTo(result.DeltaVelocity);
                _firstW.AsSpan(0, bodySet.Length).CopyTo(result.DeltaSpin);
            }
        }
        if (!(pass.Offered > 0f)) return;
        foreach (var r in rowSet)
            if (Pushes(table, r)) ReleaseWorks[r] += pass.Undriven(pass.Scale) * (table.BalanceShare[r] / pass.Offered);
        CommitPass(table, bodySet, rowSet, result, pass.Scale, _kick, _earlier);
    }

    /// <summary>What one solve of a Kick pass can pay: the balance shares of the releases that push (0 when none does); the passive
    /// work P₁s + P₂s² of the pass scaled by s; the largest part s of it that every balance share pays; and what the stores pay then.</summary>
    private readonly record struct KickPart(float Offered, float P1, float P2, float Scale, float Paid)
    {
        /// <summary>The passive work the releases pay for in the pass scaled by <paramref name="s"/>.</summary>
        public float Undriven(float s) => MathF.Max(0f, s * (P1 + s * P2));
    }

    /// <summary>The part of the solved pass every release can pay (<see cref="KickPart"/>).</summary>
    private KickPart Payable(RowTable table, ReadOnlySpan<int> rowSet, KernelResult result, float offered, float p1, float p2)
    {
        float s = 1f, own1 = 0f, own2 = 0f;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (!Pushes(table, r)) continue;
            var (first, second) = PassWork(table, k, r, _kick[r], 0f, result);
            own1 += first; own2 += second;
            s = MathF.Min(s, PaidPart(table.BalanceShare[r], offered, first, second, p1, p2, 1f));
        }
        var pass = new KickPart(offered, p1, p2, s, 0f);
        return pass with { Paid = s * (own1 + s * own2) + pass.Undriven(s) };
    }

    /// <summary>The largest part s ∈ [0, <paramref name="most"/>] of a pass at which a release's own work W₁s + W₂s², alone and with its
    /// part of the passive work P₁s + P₂s², stays within its <paramref name="share"/> of the <paramref name="offered"/> total.</summary>
    private static float PaidPart(float share, float offered, float first, float second, float p1, float p2, float most)
    {
        var part = share / offered;
        var limit = share * (1f + ReleaseWork.Rounding);
        return most * MathF.Min(EnergyCap.Scale(0f, most * first, most * most * second, limit, 0f, 0f),
            EnergyCap.Scale(0f, most * (first + part * p1), most * most * (second + part * p2), limit, 0f, 0f));
    }

    /// <summary>Solves the Kick view and records each row's impulse, 0 for every row when the solve is discarded or no release
    /// pushes, and returns the solve and the part of it the releases can pay.</summary>
    private (KernelResult Result, KickPart Pass) SolveKicks(RowTable table, ReadOnlySpan<int> rowSet, SolverDiagnostics diagnostics, int kicks)
    {
        var result = _kernel.Solve(_view, SolverPass.Kick);
        diagnostics.RecordSolve(SolverPass.Kick, _view, result);
        for (var k = 0; k < rowSet.Length; k++) _kick[rowSet[k]] = result.Discarded ? 0f : result.Lambda[k];
        SplitSharedKicks(table, kicks);
        float offered = 0f, p1 = 0f, p2 = 0f;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (Pushes(table, r)) offered += table.BalanceShare[r];
            if (table.Bound[r] == RowBoundKind.BudgetResolved) continue;
            // A push's own work is its impulse times the mean of its row's speeds before and after it.
            var (first, second) = PassWork(table, k, r, _kick[r], 0f, result);
            p1 += first; p2 += .5f * second;
        }
        if (offered > 0f) return (result, Payable(table, rowSet, result, offered, p1, p2));
        foreach (var r in rowSet) _kick[r] = 0f;
        return (result, new(0f, 0f, 0f, 1f, 0f));
    }

    /// <summary>Fits each release's bound for the second solve to its balance share, and returns whether any bound changed. Its charge for
    /// the whole pass is its own work and its part of the passive work. A release that spent its whole push, still short of its target
    /// with some of its share left, takes the push that spends the share at the response this solve measured, its speed growing with its
    /// push (<see cref="PaidPart"/>), up to <see cref="ReleaseWork.HeldPush"/> times. The largest of these growths, 1 where there is
    /// none, is how much more speed a row then gets from the others' pushes, the part of its change its own push does not explain; a
    /// release whose charge with that speed exceeds its share takes the push times share ÷ charge. Every factor is read from the one
    /// solve, so no order decides.</summary>
    private bool FitPushes(RowTable table, RowBodyTable bodies, ReadOnlySpan<int> rowSet, KernelResult result, KickPart pass)
    {
        var growth = 1f;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (!Pushes(table, r) || result.Status[k] != RowStatus.AtUpperBound) continue;
            var (first, second) = PassWork(table, k, r, _kick[r], 0f, result);
            growth = MathF.Max(growth, Growth(table.BalanceShare[r], pass, first, second));
        }
        var changed = false;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (!Pushes(table, r)) continue;
            var (first, second) = PassWork(table, k, r, _kick[r], 0f, result);
            var share = table.BalanceShare[r];
            var fit = result.Status[k] == RowStatus.AtUpperBound ? Growth(share, pass, first, second) : 1f;
            // The speed its own push gives a free row at most; the rest of the row's change came from the others.
            var alone = .5f * _kick[r] * _kick[r] / BudgetResolver.EffectiveMass(table, bodies, r);
            var charge = first + second + (growth - 1f) * MathF.Max(0f, second - alone) + pass.Undriven(growth) * (share / pass.Offered);
            if (fit <= 1f && charge > share * (1f + ReleaseWork.Rounding)) fit = share / charge;
            if (fit == 1f) continue;
            _view.Upper[k] = _kick[r] * fit;
            changed = true;
        }
        return changed;
    }

    /// <summary>How many times its push of the solved pass a release's balance share pays for, from 1 to
    /// <see cref="ReleaseWork.HeldPush"/>.</summary>
    private static float Growth(float share, KickPart pass, float first, float second)
    {
        var times = PaidPart(share, pass.Offered, first, second, pass.P1, pass.P2, ReleaseWork.HeldPush);
        return times > 1f + ReleaseWork.Rounding ? times : 1f;
    }

    /// <summary>True for a release row that pushes in the Kick pass, one of the pass's payers.</summary>
    private bool Pushes(RowTable table, int r) => BudgetResolver.IsRelease(table, r) && _kick[r] > 0f;

    /// <summary>A budgeted row's work over a pass scaled by s, W₁s + W₂s² (Physics Core §5.6 item 4, pass work), row
    /// <paramref name="k"/> of the pass's view: a release's <see cref="ReleaseWork"/> of its increment
    /// <paramref name="impulse"/>; any other row's change of its charge λ·J·v, λ its total with <paramref name="earlier"/> from the
    /// passes before.</summary>
    private (float First, float Second) PassWork(RowTable table, int k, int r, float impulse, float earlier, KernelResult result)
    {
        var speed = _view.RowVelocity(k, _view.Velocity, _view.Spin);
        var change = _view.RowVelocity(k, result.DeltaVelocity, result.DeltaSpin);
        return BudgetResolver.IsRelease(table, r)
            ? (ReleaseWork.Of(impulse, speed, speed), .5f * impulse * change)
            : (earlier * change + impulse * speed, impulse * change);
    }

    /// <summary>A kinetic energy cap with the rounding of the two energies compared with it (<see cref="ReleaseWork.Rounding"/>), without
    /// which the last digit would decide whether the pass acts at all. The whole pass's own energy is no part of it: where a body is held
    /// from two sides it grows without bound, and the allowance with it.</summary>
    private static float Rounded(float cap, float k0) => cap + ReleaseWork.Rounding * (k0 + cap);

    /// <summary>Commits a pass scaled by <paramref name="s"/>: each release's work, its rows' <paramref name="increments"/> and its
    /// group's velocities.</summary>
    private void CommitPass(RowTable table, ReadOnlySpan<int> bodySet, ReadOnlySpan<int> rowSet, KernelResult result, float s,
        float[] increments, float[] earlier)
    {
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            if (BudgetResolver.IsRelease(table, r))
            {
                var (first, second) = PassWork(table, k, r, increments[r], earlier[r], result);
                ReleaseWorks[r] += s * (first + s * second);
            }
            increments[r] *= s;
        }
        for (var k = 0; k < bodySet.Length; k++)
        {
            _v[bodySet[k]] += s * result.DeltaVelocity[k];
            _w[bodySet[k]] += s * result.DeltaSpin[k];
        }
    }

    /// <summary>One restitution group's PostBounce pass from the Relax velocities, then L7's restitution energy cap: the group's kinetic
    /// energy is held to max(E_relaxed, E_start + W_Relax) + W_PostBounce by the largest factor s ∈ [0, 1] on the pass's velocity
    /// change and impulse increments, E_start its kinetic energy at the substep's start before the loads plus its gravity work over the
    /// substep's displacement (<see cref="RowBodyTable.GravityWork"/>), so its mechanical energy never rises across a bounce, and W the
    /// work of its budgeted rows over each pass (<see cref="PassWork"/>; Physics Core §5.6 item 4).</summary>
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
            _postBounce[r] = result.Lambda[k];
            if (table.Bound[r] != RowBoundKind.BudgetResolved) continue;
            relaxWork += _relax[r] * _view.RowVelocity(k, _view.Velocity, _view.Spin);
            var (first, second) = PassWork(table, k, r, _postBounce[r], _relax[r], result);
            w1 += first; w2 += second;
        }
        var cap = Rounded(MathF.Max(relaxed, start + relaxWork), relaxed);
        CommitPass(table, bodySet, rowSet, result, EnergyCap.Scale(relaxed, k1, k2, cap, w1, w2), _postBounce, _relax);
    }

    private void SetState(Vector3[] velocity, Vector3[] spin, float[]? start, float[]? earlier, bool[] active, BoxSide[] side)
    {
        _state.Velocity = velocity; _state.Spin = spin; _state.StartImpulse = start; _state.EarlierImpulse = earlier;
        _state.Active = active; _state.Side = side;
    }

    /// <summary>Warm application (Physics Core §5.5 row laws), in the canonical row order: exact rows, <c>Declared</c> rows among them,
    /// take the activity and side each pass ended with before; each <c>Coulomb</c> block the impulses of the previous block its pair and patch normal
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
            _pushActive[r] = warm.PushActive;
            _pushSide[r] = warm.PushSide;
            if (!Islands.RowAsleep[r]) continue;
            _held[r] = warm.Impulse.X;
            _relaxActive[r] = warm.Active;
            _relaxSide[r] = warm.Side;
            _committed[r] = true;
        }
    }

    /// <summary>Warm-applies the <c>Coulomb</c> block whose first row in canonical order is <paramref name="r"/>: the remembered impulse
    /// is a vector in space, and each row takes the share along its own direction of this substep. The directions are perpendicular
    /// unit vectors, so the shares together are never longer than the vector.</summary>
    private void WarmBlock(RowTable table, RowBodyTable bodies, int r)
    {
        var rows = _blockRows.AsSpan(table.CoulombBlock[r] * RowTable.BlockRows, RowTable.BlockRows);
        var head = table.MatchBlock(rows[0]);
        if (head < 0) return;
        var warm = table.Warm[head];
        var radius = table.Coefficient[r] * MathF.Max(0f, warm.NormalTotal);
        var squared = 0f;
        for (var k = 0; k < rows.Length; k++) if (rows[k] >= 0) squared += Square(Vector3.Dot(warm.Impulse, table.Direction[rows[k]]));
        var length = MathF.Sqrt(squared);
        var scale = length > radius ? radius / length : 1f;
        for (var k = 0; k < rows.Length; k++)
        {
            var row = rows[k];
            if (row < 0) continue;
            var impulse = Vector3.Dot(warm.Impulse, table.Direction[row]) * scale;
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

    /// <summary>The warm commit (L8), into the rows' slots for the next substep: every committed exact row's impulse with its activity
    /// and side after Push and after Relax, and a <c>Coulomb</c> block, on its head, with its impulse in space without the Kick pass and its normal rows'
    /// committed total. A row that committed nothing keeps nothing.</summary>
    private void KeepImpulses(RowTable table)
    {
        for (var o = 0; o < table.RowCount; o++)
        {
            var r = table.Order[o];
            if (table.Bound[r] != RowBoundKind.Coulomb)
                table.Warm[r] = !_committed[r] ? default : new(true, _relaxActive[r], _relaxSide[r], new(Impulse[r], 0f, 0f), 0f, default, o)
                {
                    PushActive = _pushActive[r],
                    PushSide = _pushSide[r],
                };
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
        foreach (var row in rows) if (row >= 0) impulse += WithoutKick(row) * table.Direction[row];
        var normal = 0f;
        for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++)
            normal += table.NormalShare[i] * Impulse[table.NormalRows[i]];
        table.Warm[rows[0]] = new(true, false, default, impulse, normal, table.PatchNormal[r], place);
    }

    /// <summary><c>Coulomb</c> row <paramref name="r"/>'s impulse in this substep without its Kick pass. A kick is over with its substep,
    /// so the next one does not start from the grip it pressed, which would hold back a body that is already leaving.</summary>
    private float WithoutKick(int r) => _relax[r] + _postBounce[r] + _held[r];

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
