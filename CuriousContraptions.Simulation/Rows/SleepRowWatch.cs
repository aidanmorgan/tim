namespace CuriousContraptions.Simulation.Rows;

/// <summary>D8's row rule (ENGINE-ISLANDS-SLEEP; Physics Core §5.3): every body a row touches is named for the partition (as a wake
/// request names it) when that row differs from the substep before: added, removed, or changed in a value its declaration, a command,
/// a supply or an engagement sets. A sleeping body so named wakes; an awake one restarts its quiet count, so a change on the very substep
/// a body would fall asleep is not lost. One rule covers every such cause, a drive's target or supply, a transmission engaging or
/// opening, a retention released, a span cut, a finite-work release admitted, without a producer per cause.
/// <para>The compared values never follow motion, so a quiet body's own small movement changes none of them: a row's identity (its warm
/// key) and bound kind, side and passes; the velocity targets of a <c>Rigid</c> or <c>Declared</c> row (a commanded or declared speed;
/// a <c>Soft</c> or <c>Speculative</c> row's targets follow its position error); a <c>Declared</c> row's stiffness and damping; a
/// <c>Fixed</c> row's bounds; the effort limit, power limit and demand; whether a store pays the row and how many lanes do; and how many
/// of its payers pass the payable test at the substep's start (<see cref="LedgerPayers.Delivers"/> on the balance or share the
/// committed state opened them with, a row value), so a store or share emptied by another consumer wakes the row it no longer pays.
/// Contact rows (normals, friction patches, rolling rows) are left out: the narrowphase makes them from geometry, an awake body's contact
/// joins its island at the partition, and a sleeping body's colliders do not move (a changed shape is <see cref="WakeCause.ShapeChange"/>).
/// Budget resolution follows motion and other islands' draws, so the rule reads the table after the ledger assigns its lanes and before
/// L4 resolves its budgets.</para>
/// <para>The values of the substep before lie by row slot and are carried state: a tick's candidate keeps them only when the device
/// commits the candidate (<see cref="Keep"/>), and a discarded candidate's are rolled back (<see cref="Discard"/>), so a retry compares
/// against the committed tick's own rows. A new engine advancing a committed world counts every row as added on its first substep, so a
/// change it cannot see is never lost: at worst a sleeping body wakes once and sleeps again.</para></summary>
internal sealed class SleepRowWatch
{
    /// <summary>Per row slot: whether the row was compared in the substep before, and the values it had.</summary>
    private bool[] _watched = [], _keptWatched = [];
    private RowValues[] _values = [], _keptValues = [];

    /// <summary>Names for the partition (<see cref="RowBodyTable.WakeRequested"/>) every body of <paramref name="bodies"/> a row of
    /// <paramref name="table"/> added, removed or changed since the substep before touches, then records this substep's rows; its
    /// payers are read from <paramref name="payers"/>, the substep's ledger as the committed state opened it.</summary>
    public void Compare(RowTable table, RowBodyTable bodies, LedgerPayers payers)
    {
        Grow(ref _watched, table.SlotCount); Grow(ref _values, table.SlotCount);
        foreach (var r in table.Retired)
        {
            if (!_watched[r]) continue;
            _watched[r] = false;
            Name(bodies, table.CoSolveKey(r));
        }
        foreach (var r in table.Rows)
        {
            if (IsContact(table.Key[r].Family)) continue;
            var key = table.CoSolveKey(r);
            if (key.Length == 0) continue;
            var values = Values(table, r, payers);
            if (_watched[r] && _values[r] == values) continue;
            _watched[r] = true;
            _values[r] = values;
            Name(bodies, key);
        }
    }

    /// <summary>Keeps the values the committed tick ended with: a later <see cref="Discard"/> returns to them.</summary>
    public void Keep()
    {
        Grow(ref _keptWatched, _watched.Length); Grow(ref _keptValues, _values.Length);
        _watched.CopyTo(_keptWatched, 0);
        _values.CopyTo(_keptValues, 0);
    }

    /// <summary>Rolls the values back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard()
    {
        Grow(ref _keptWatched, _watched.Length); Grow(ref _keptValues, _values.Length);
        _keptWatched.AsSpan(0, _watched.Length).CopyTo(_watched);
        _keptValues.AsSpan(0, _values.Length).CopyTo(_values);
    }

    /// <summary>Whether the narrowphase makes rows of <paramref name="family"/> from geometry.</summary>
    internal static bool IsContact(RowFamily family) =>
        family is RowFamily.ContactNormal or RowFamily.FrictionPatch or RowFamily.RollingRow;

    private static RowValues Values(RowTable table, int r, LedgerPayers payers)
    {
        var softness = table.Softness[r];
        var commanded = softness is RowSoftness.Rigid or RowSoftness.Declared;
        var declared = softness == RowSoftness.Declared;
        var fixedBound = table.Bound[r] == RowBoundKind.Fixed;
        return new(table.Bound[r], table.Side[r], table.PassMask[r],
            declared ? table.Stiffness[r] : 0f, declared ? table.Damping[r] : 0f,
            commanded ? table.TargetPush[r] : 0f, commanded ? table.TargetRelax[r] : 0f,
            commanded ? table.TargetPostBounce[r] : 0f, commanded ? table.TargetKick[r] : 0f,
            fixedBound ? table.Lower[r] : 0f, fixedBound ? table.Upper[r] : 0f,
            table.EffortLimit[r], table.PowerLimit[r], table.Demand[r], table.StorePayer[r] >= 0, table.ConsumerCount[r],
            Payable(table, r, payers));
    }

    /// <summary>How many of row <paramref name="r"/>'s payers (its store payer and each consumer's) pass the payable test on what they
    /// hold at the substep's start.</summary>
    private static int Payable(RowTable table, int r, LedgerPayers payers)
    {
        var store = table.StorePayer[r];
        var payable = store >= 0 && payers.Delivers(store, payers.Amount[store]) ? 1 : 0;
        foreach (var consumer in table.Consumer.AsSpan(table.ConsumerStart[r], table.ConsumerCount[r]))
            if (payers.Delivers(consumer.Payer, payers.Amount[consumer.Payer])) payable++;
        return payable;
    }

    private static void Name(RowBodyTable bodies, ReadOnlySpan<uint> handles)
    {
        foreach (var handle in handles)
        {
            var i = bodies.IndexOf(handle);
            if (i >= 0) bodies.WakeRequested[i] = true;
        }
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    /// <summary>The values of a row the rule compares (<see cref="SleepRowWatch"/>); a value the row's kind does not set reads 0.</summary>
    private readonly record struct RowValues(RowBoundKind Bound, BudgetSide Side, RowPasses Passes, float Stiffness, float Damping,
        float TargetPush, float TargetRelax, float TargetPostBounce, float TargetKick, float Lower, float Upper, float EffortLimit,
        float PowerLimit, float Demand, bool StorePays, int Lanes, int Payable);
}
