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
/// <para>The record of the substep before is carried state: a tick's candidate keeps it only when the device commits the candidate
/// (<see cref="Keep"/>), and a discarded candidate's is rolled back (<see cref="Discard"/>), so a retry compares against the committed
/// tick's own rows. A watch with no record yet (a new engine advancing a committed world) counts every row as added on its first
/// substep, so a change it cannot see is never lost: at worst a sleeping body wakes once and sleeps again.</para></summary>
internal sealed class SleepRowWatch
{
    private Record _previous = new(), _next = new();
    private readonly Record _kept = new();
    private bool[] _matched = [];

    /// <summary>Names for the partition (<see cref="RowBodyTable.WakeRequested"/>) every body of <paramref name="bodies"/> a row of
    /// <paramref name="table"/> added, removed or changed since the substep before touches, then records this substep's rows; its
    /// payers are read from <paramref name="payers"/>, the substep's ledger as the committed state opened it.</summary>
    public void Compare(RowTable table, RowBodyTable bodies, LedgerPayers payers)
    {
        _next.Clear();
        Grow(ref _matched, _previous.Count);
        Array.Clear(_matched, 0, _previous.Count);
        for (var r = 0; r < table.Count; r++)
        {
            if (IsContact(table.Key[r].Family)) continue;
            var key = table.CoSolveKey(r);
            if (key.Length == 0) continue;
            var values = Values(table, r, payers);
            _next.Add(table.WarmKey[r], values, key);
            if (_previous.Recorded && _previous.Rows.TryGetValue(table.WarmKey[r], out var before))
            {
                _matched[before] = true;
                if (_previous.Values[before] == values) continue;
            }
            Name(bodies, key);
        }
        if (_previous.Recorded)
            for (var before = 0; before < _previous.Count; before++)
                if (!_matched[before]) Name(bodies, _previous.BodiesOf(before));
        (_previous, _next) = (_next, _previous);
        _previous.Recorded = true;
    }

    /// <summary>Keeps the record the committed tick ended with: a later <see cref="Discard"/> returns to it.</summary>
    public void Keep() => _kept.CopyFrom(_previous);

    /// <summary>Rolls the record back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard() => _previous.CopyFrom(_kept);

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

    /// <summary>One substep's watched rows: each row's values and the bodies it touches, found by its warm key.</summary>
    private sealed class Record
    {
        public readonly Dictionary<RowWarmKey, int> Rows = [];
        public RowValues[] Values = [];
        public int[] BodyStart = [], BodyCount = [];
        public uint[] Bodies = [];
        public int Count, Entries;
        public bool Recorded;

        public ReadOnlySpan<uint> BodiesOf(int row) => Bodies.AsSpan(BodyStart[row], BodyCount[row]);

        public void Clear()
        {
            Rows.Clear();
            Count = Entries = 0;
            Recorded = false;
        }

        public void Add(RowWarmKey key, RowValues values, ReadOnlySpan<uint> bodies)
        {
            var row = Count++;
            Grow(ref Values, Count); Grow(ref BodyStart, Count); Grow(ref BodyCount, Count);
            Grow(ref Bodies, Entries + bodies.Length);
            Rows[key] = row;
            Values[row] = values;
            BodyStart[row] = Entries;
            BodyCount[row] = bodies.Length;
            bodies.CopyTo(Bodies.AsSpan(Entries));
            Entries += bodies.Length;
        }

        public void CopyFrom(Record other)
        {
            Rows.Clear();
            foreach (var (key, row) in other.Rows) Rows[key] = row;
            Count = other.Count; Entries = other.Entries; Recorded = other.Recorded;
            Grow(ref Values, Count); Grow(ref BodyStart, Count); Grow(ref BodyCount, Count); Grow(ref Bodies, Entries);
            Array.Copy(other.Values, Values, Count); Array.Copy(other.BodyStart, BodyStart, Count);
            Array.Copy(other.BodyCount, BodyCount, Count); Array.Copy(other.Bodies, Bodies, Entries);
        }
    }
}
