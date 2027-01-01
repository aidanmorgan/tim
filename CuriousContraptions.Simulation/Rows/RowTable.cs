using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A row's place in the canonical row order after its co-solve key (Physics Core §8): its family, then its source table,
/// source handle (for a contact pair or a release kicking one, the pair's (min, max) collider handles in <see cref="Pair"/>), its row
/// index within the source and its feature (a contact normal's <c>FeatureId</c>, a friction patch's or rolling row's patch index). By this key
/// the table finds the slot the row had in the substep before.</summary>
internal readonly record struct RowOrderKey(RowFamily Family, RowSourceTable Table, ulong Source, ulong Pair, int RowIndex, uint Feature);

/// <summary>Where a row comes from (Physics Core §5.5 <c>warmKey</c>), as the capture reactions and the shortfall records read it: its
/// source table, source handle and row index (an L2S row source's emitting declaration and that declaration's own row index, never its
/// slot in the <c>RowSources</c> table), and a contact normal's <c>FeatureId</c>. It finds no row again; <see cref="RowOrderKey"/>
/// does.</summary>
internal readonly record struct RowWarmKey(RowSourceTable Table, ulong Source, ulong Pair, int RowIndex, uint Feature);

/// <summary>The one <c>Row</c> table L4 writes and L5 partitions (Physics Core §5.5; story ENGINE-ROW-KERNEL, row table layout): a set
/// of flat columns, one per field. A row's variable-length fields are a start and a count into one column each: its (body handle,
/// linear and angular <c>f32</c> Jacobian) entries, a <c>Coulomb</c> bound's normal rows and its co-solve key's bodies; <c>vTarget</c>
/// is four columns, one per pass. Every other field is fixed width. A row's keys, bodies and warm values stay with its slot
/// (<see cref="Sort"/>, <see cref="Warm"/>); everything else is written new in every substep.</summary>
internal sealed partial class RowTable
{
    // ---- entries ----
    public int[] EntryStart = [], EntryCount = [];
    public uint[] EntryBody = [];
    public Vector3[] EntryTranslation = [], EntryAngular = [];
    public int Entries;
    // ---- law ----
    public float[] Error = [];
    public float[] TargetPush = [], TargetRelax = [], TargetPostBounce = [], TargetKick = [];
    public RowSoftness[] Softness = [];
    /// <summary>A <c>Declared</c> row's k and c; a <c>Soft</c> row's frequency (Hz) and damping ratio.</summary>
    public float[] Stiffness = [], Damping = [];
    /// <summary>What the row's C measures, and its push cap (v_push, or v_push/r for an angular row; +∞ for a row without a Push
    /// bias), which also clamps a redundant set's fitted Push targets (Solver Annex, redundant rows).</summary>
    public RowMeasure[] Measure = [];
    public float[] PushCap = [];
    /// <summary>A contact normal row's pair restitution e and bounce threshold (m/s), and its approach speed −J·v at the substep's
    /// start state before the substep's L2S loads (Physics Core §5.6 item 4), which L7's bouncing test and bounce target, the
    /// <c>ContactWork</c> admission and the contact observations read; 0 for other rows.</summary>
    public float[] Restitution = [], BounceThreshold = [], Approach = [];
    /// <summary>A <c>Coulomb</c> row's patch normal, which its friction warm key matches against the previous substep's patches of its
    /// collider pair (Physics Core §5.6 item 3); zero for other rows.</summary>
    public Vector3[] PatchNormal = [];
    /// <summary>A <c>Coulomb</c> row's unit direction in space: a friction tangent, the patch normal for the twist, or the axis a rolling
    /// row turns about. A block's directions are perpendicular to each other. They are chosen anew in each substep, so what the block
    /// remembers is kept as one vector in space (<see cref="RowWarm.Impulse"/>); zero for other rows.</summary>
    public Vector3[] Direction = [];
    // ---- bound ----
    public RowBoundKind[] Bound = [];
    public float[] Lower = [], Upper = [], Coefficient = [];
    /// <summary>A row's normal-row list, a start and a count into <see cref="NormalRows"/> with one <see cref="NormalShare"/> each: a
    /// <c>Coulomb</c> row's normal rows, whose impulses its bound sums each times its share (1 for a contact normal row; for a
    /// <c>ContactWork</c> release row, its patch's share of the kick); and a <c>ContactWork</c> release row's contacts, every contact
    /// normal row between its owner and its target, each counted by its share of the kick (Multi-Domain §1, contact work). The Kick
    /// pass's admission writes a release's shares; before it they are 0.</summary>
    public int[] NormalStart = [], NormalCount = [], CoulombBlock = [];
    public int[] NormalRows = [];
    public float[] NormalShare = [];
    public int Normals;
    /// <summary>A <c>BudgetResolved</c> row's effort limit (an impulse bound before L4 resolves its budget).</summary>
    public float[] EffortLimit = [];
    /// <summary>A <c>BudgetResolved</c> row's ledger terms (Multi-Domain §1, drive ledger): the sides its cap bounds, its power limit P_max
    /// (+∞ without a rating), its demand on a shared store's balance (a drive's rated power × h), and its payer set: its store payer (an
    /// index into the substep's <see cref="LedgerPayers"/>, −1 for none), whose offer L4 resolves as its balance share
    /// (<see cref="BalanceShare"/>), and its consumer set, a start and a count into the consumer columns: a drive's grant payers, one per
    /// closed source lane, each with its substep share, or a capture's driving sources, each with the energy its allocation carries.
    /// L4 writes its resolved cap λ_cap and its balance share B_share, the energy its store payer offers it, which L8's charge weighs
    /// that member by.</summary>
    public BudgetSide[] Side = [];
    public float[] PowerLimit = [], Demand = [], ImpulseCap = [], BalanceShare = [];
    public int[] StorePayer = [], ConsumerStart = [], ConsumerCount = [];
    public LedgerConsumer[] Consumer = [];
    public int Consumers;
    // ---- placement ----
    public RowPasses[] PassMask = [];
    /// <summary>Each row's co-solve key, its bodies' handles in ascending order: every slot has <see cref="_bodiesPerSlot"/> places.</summary>
    private uint[] _coSolveBodies = [];
    private int[] _coSolveCount = [];
    private int _bodiesPerSlot = 8;
    public RowOrderKey[] Key = [];
    public RowWarmKey[] WarmKey = [];

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    /// <summary>Takes <paramref name="step"/> over every column that has a place for each slot.</summary>
    private void EachColumn<TStep>(TStep step) where TStep : struct, IColumnStep
    {
        step.Take(ref EntryStart, 1); step.Take(ref EntryCount, 1); step.Take(ref Error, 1); step.Take(ref TargetPush, 1);
        step.Take(ref TargetRelax, 1); step.Take(ref TargetPostBounce, 1); step.Take(ref TargetKick, 1); step.Take(ref Softness, 1);
        step.Take(ref Stiffness, 1); step.Take(ref Damping, 1); step.Take(ref Measure, 1); step.Take(ref PushCap, 1);
        step.Take(ref Restitution, 1); step.Take(ref BounceThreshold, 1); step.Take(ref Approach, 1); step.Take(ref PatchNormal, 1);
        step.Take(ref Direction, 1); step.Take(ref Bound, 1); step.Take(ref Lower, 1); step.Take(ref Upper, 1); step.Take(ref Coefficient, 1);
        step.Take(ref NormalStart, 1); step.Take(ref NormalCount, 1); step.Take(ref CoulombBlock, 1); step.Take(ref EffortLimit, 1);
        step.Take(ref Side, 1); step.Take(ref PowerLimit, 1); step.Take(ref Demand, 1); step.Take(ref ImpulseCap, 1);
        step.Take(ref BalanceShare, 1); step.Take(ref StorePayer, 1); step.Take(ref ConsumerStart, 1); step.Take(ref ConsumerCount, 1);
        step.Take(ref PassMask, 1); step.Take(ref Warm, 1); step.Take(ref _ring, 1); step.Take(ref _claimed, 1);
        step.Take(ref Key, 1); step.Take(ref WarmKey, 1); step.Take(ref _coSolveBodies, _bodiesPerSlot); step.Take(ref _coSolveCount, 1);
        step.Take(ref Order, 1); step.Take(ref _emitted, 1); step.Take(ref _previous, 1); step.Take(ref _place, 1);
        step.Take(ref _stamp, 1); step.Take(ref _placed, 1); step.Take(ref _state, 1);
    }

    /// <summary>A copy that shares nothing with this table (the solver kernel's test interface).</summary>
    public RowTable Copy()
    {
        var copy = (RowTable)MemberwiseClone();
        var own = new CloneColumns();
        copy.EachColumn(own);
        own.Take(ref copy.EntryBody, 1); own.Take(ref copy.EntryTranslation, 1); own.Take(ref copy.EntryAngular, 1);
        own.Take(ref copy.NormalRows, 1); own.Take(ref copy.NormalShare, 1); own.Take(ref copy.Consumer, 1);
        own.Take(ref copy._keptState, 1); own.Take(ref copy._keptWarm, 1); own.Take(ref copy._keptEmitted, 1);
        (copy._slotOf, copy._rings) = (new(_slotOf, _slotOf.Comparer), new(_rings, _rings.Comparer));
        (copy._free, copy._retired, copy._joined, copy._released) = ([.. _free], [.. _retired], [.. _joined], [.. _released]);
        (copy._insertedInTick, copy._retiredInTick, copy._bodiesBefore) = ([.. _insertedInTick], [.. _retiredInTick], [.. _bodiesBefore]);
        copy._orderSpare = [];
        return copy;
    }

    /// <summary>Opens a row: a rigid fixed equality row in every pass with its keys; its entries follow through <see cref="AddEntry"/>.
    /// Returns its slot. A key that this substep already has is refused.</summary>
    public int Add(RowOrderKey key, RowWarmKey warmKey, RowSoftness softness, RowBoundKind bound, RowPasses passes)
    {
        CloseRow();
        var r = SlotFor(key, warmKey, bound);
        _last = r;
        // Every column but the keys, the bodies and the warm values is reset, so no value outlives the substep that gave it.
        EntryStart[r] = Entries; EntryCount[r] = 0; Error[r] = 0f;
        TargetPush[r] = TargetRelax[r] = TargetPostBounce[r] = TargetKick[r] = 0f;
        Softness[r] = softness; Stiffness[r] = 0f; Damping[r] = 0f; Bound[r] = bound;
        Measure[r] = RowMeasure.Linear; PushCap[r] = float.PositiveInfinity;
        Restitution[r] = 0f; BounceThreshold[r] = 0f; Approach[r] = 0f; PatchNormal[r] = Direction[r] = Vector3.Zero;
        Lower[r] = float.NegativeInfinity; Upper[r] = float.PositiveInfinity; Coefficient[r] = 0f; EffortLimit[r] = 0f;
        NormalStart[r] = Normals; NormalCount[r] = 0; CoulombBlock[r] = -1; PassMask[r] = passes;
        Side[r] = BudgetSide.TwoSided; PowerLimit[r] = float.PositiveInfinity; Demand[r] = 0f; ImpulseCap[r] = 0f; BalanceShare[r] = 0f;
        StorePayer[r] = -1; ConsumerStart[r] = Consumers; ConsumerCount[r] = 0;
        return r;
    }

    /// <summary>Appends a dynamic body's entry to the last row opened. A body the row already holds has its Jacobian added to its one
    /// entry, so a row holds one entry per body.</summary>
    public void AddEntry(uint body, Vector3 linear, Vector3 angular)
    {
        var r = _last;
        for (var x = EntryStart[r]; x < EntryStart[r] + EntryCount[r]; x++)
        {
            if (EntryBody[x] != body) continue;
            EntryTranslation[x] += linear; EntryAngular[x] += angular;
            return;
        }
        var e = Entries++;
        Grow(ref EntryBody, Entries); Grow(ref EntryTranslation, Entries); Grow(ref EntryAngular, Entries);
        EntryBody[e] = body; EntryTranslation[e] = linear; EntryAngular[e] = angular;
        EntryCount[r]++;
    }

    /// <summary>Adds <paramref name="normal"/> to the normal-row list of the last row opened, with share <paramref name="share"/>.</summary>
    public void AddNormalRow(int normal, float share)
    {
        Grow(ref NormalRows, Normals + 1);
        Grow(ref NormalShare, Normals + 1);
        NormalShare[Normals] = share;
        NormalRows[Normals++] = normal;
        NormalCount[_last]++;
    }

    /// <summary>The share row <paramref name="r"/>'s normal-row list gives <paramref name="normal"/>; 0 when it does not list it.</summary>
    public float NormalShareOf(int r, int normal)
    {
        for (var i = NormalStart[r]; i < NormalStart[r] + NormalCount[r]; i++) if (NormalRows[i] == normal) return NormalShare[i];
        return 0f;
    }

    /// <summary>Adds one consumer, a payer and the energy its allocation carries (J), to the last row's consumer set.</summary>
    public void AddConsumer(int payer, float energy) => AddConsumer(_last, payer, energy);

    /// <summary>Adds one consumer, a payer and its energy (J), to row <paramref name="r"/>'s consumer set. A set is one contiguous run of
    /// the consumer columns, so a row's consumers are added together; a row whose set is not the last run is refused.</summary>
    public void AddConsumer(int r, int payer, float energy)
    {
        if (ConsumerCount[r] == 0) ConsumerStart[r] = Consumers;
        else if (ConsumerStart[r] + ConsumerCount[r] != Consumers)
            throw new InvalidOperationException("A row's consumer set must be added as one contiguous run.");
        Grow(ref Consumer, Consumers + 1);
        Consumer[Consumers++] = new(payer, energy);
        ConsumerCount[r]++;
    }

    /// <summary>Row <paramref name="r"/>'s co-solve key: the dynamic bodies it acts on, in ascending order.</summary>
    public ReadOnlySpan<uint> CoSolveKey(int r) => _coSolveBodies.AsSpan(r * _bodiesPerSlot, _coSolveCount[r]);

    public float Target(int r, SolverPass pass) => pass switch
    {
        SolverPass.Push => TargetPush[r],
        SolverPass.Relax => TargetRelax[r],
        SolverPass.PostBounce => TargetPostBounce[r],
        _ => TargetKick[r],
    };

    /// <summary>Whether row <paramref name="r"/> keeps its island awake (Physics Core §5.3, sleep rule), read from its data alone: a
    /// <c>Rigid</c> budgeted row (any drive, a release) with a non-zero target in a pass it acts in, a <c>Coulomb</c> row with a non-zero
    /// target (a moving surface), or a <c>Declared</c> row with damping c &gt; 0 and a non-zero target v_T (a rotary capture's row
    /// toward Ω). A speculative row's −s/h, a Push bias and a bounce target keep nothing awake, since none of them is read.</summary>
    public bool HoldsAwake(int r) => Softness[r] switch
    {
        RowSoftness.Speculative => false,
        RowSoftness.Declared => Damping[r] > 0f && TargetRelax[r] != 0f,
        RowSoftness.Rigid when Bound[r] == RowBoundKind.BudgetResolved =>
            ((PassMask[r] & RowPasses.Relax) != 0 && TargetRelax[r] != 0f) || ((PassMask[r] & RowPasses.Kick) != 0 && TargetKick[r] != 0f),
        _ => Bound[r] == RowBoundKind.Coulomb && TargetRelax[r] != 0f,
    };
}

/// <summary>One step over the columns of a table: <paramref name="width"/> is the number of places a column has for each entry.</summary>
internal interface IColumnStep
{
    void Take<T>(ref T[] column, int width);
}

/// <summary>Makes every column long enough for <paramref name="count"/> entries, with its contents kept.</summary>
internal readonly struct GrowColumns(int count) : IColumnStep
{
    public void Take<T>(ref T[] column, int width)
    {
        if (column.Length < count * width) Array.Resize(ref column, Math.Max(count * width, 2 * column.Length));
    }
}

/// <summary>Gives a copied table its own columns.</summary>
internal readonly struct CloneColumns : IColumnStep
{
    public void Take<T>(ref T[] column, int width) => column = (T[])column.Clone();
}

/// <summary>The canonical row order (Physics Core §8): rows sort first by their co-solve key, the sorted dynamic body handles compared
/// element by element (a key that is a prefix of another sorts first); then by family; then by table id, source handle, pair, row
/// index and feature. The key is total: no two rows of a view share it.</summary>
internal static class CanonicalRowOrder
{
    public static int Compare(RowTable table, int a, int b)
    {
        var bodies = CompareBodies(table.CoSolveKey(a), table.CoSolveKey(b));
        return bodies != 0 ? bodies : Compare(table.Key[a], table.Key[b]);
    }

    public static int CompareBodies(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b)
    {
        var n = Math.Min(a.Length, b.Length);
        for (var i = 0; i < n; i++)
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        return a.Length.CompareTo(b.Length);
    }

    public static int Compare(RowOrderKey a, RowOrderKey b)
    {
        var c = a.Family.CompareTo(b.Family);
        if (c == 0) c = a.Table.CompareTo(b.Table);
        if (c == 0) c = a.Source.CompareTo(b.Source);
        if (c == 0) c = a.Pair.CompareTo(b.Pair);
        if (c == 0) c = a.RowIndex.CompareTo(b.RowIndex);
        if (c == 0) c = a.Feature.CompareTo(b.Feature);
        return c;
    }

    /// <summary>A collider pair's canonical handle (min(A, B), max(A, B)) packed high to low (Physics Core §5.3).</summary>
    public static ulong Pair(uint colliderA, uint colliderB) =>
        ((ulong)Math.Min(colliderA, colliderB) << 32) | Math.Max(colliderA, colliderB);
}
