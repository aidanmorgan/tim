using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A row's place in the canonical row order after its co-solve key (Physics Core §8): its family, then its source table,
/// source handle (for a contact pair or a release kicking one, the pair's (min, max) collider handles in <see cref="Pair"/>), its row
/// index within the source and its feature (a contact normal's <c>FeatureId</c>, a friction patch's or rolling row's patch index).</summary>
internal readonly record struct RowOrderKey(RowFamily Family, RowSourceTable Table, ulong Source, ulong Pair, int RowIndex, uint Feature);

/// <summary>A row's identity across substeps (Physics Core §5.5 <c>warmKey</c>): its source table, source handle and row index (an
/// L2S row source's emitting declaration and that declaration's own row index, never its slot in the <c>RowSources</c> table), and
/// a contact normal's <c>FeatureId</c>. The colliders' <c>shapeEpoch</c>s the row reads complete it (<see cref="RowTable.ShapeEpochs"/>).</summary>
internal readonly record struct RowWarmKey(RowSourceTable Table, ulong Source, ulong Pair, int RowIndex, uint Feature);

/// <summary>The one <c>Row</c> table L4 writes and L5 partitions (Physics Core §5.5; story ENGINE-ROW-KERNEL, row table layout): a set
/// of flat columns, one per field. A row's variable-length fields are a start and a count into one column each: its (body handle,
/// linear and angular <c>f32</c> Jacobian) entries, a <c>Coulomb</c> bound's normal rows, its co-solve key's bodies and its warm key's
/// collider <c>shapeEpoch</c>s; <c>vTarget</c> is four columns, one per pass. Every other field is fixed width.</summary>
internal sealed class RowTable
{
    public int Count;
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
    public int[] CoSolveStart = [], CoSolveCount = [];
    public uint[] CoSolveBodies = [];
    public int CoSolveEntries;
    public RowOrderKey[] Key = [];
    public RowWarmKey[] WarmKey = [];
    public int[] ShapeEpochStart = [], ShapeEpochCount = [];
    public uint[] ShapeEpochs = [];
    public int Epochs;
    /// <summary>Row indices in the canonical row order, after <see cref="Sort"/>.</summary>
    public int[] Order = [];

    public void Clear() { Count = 0; Entries = 0; Normals = 0; CoSolveEntries = 0; Epochs = 0; Consumers = 0; }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    private void GrowRows(int n)
    {
        Grow(ref EntryStart, n); Grow(ref EntryCount, n); Grow(ref Error, n); Grow(ref TargetPush, n); Grow(ref TargetRelax, n);
        Grow(ref TargetPostBounce, n); Grow(ref TargetKick, n); Grow(ref Softness, n); Grow(ref Stiffness, n); Grow(ref Damping, n);
        Grow(ref Measure, n); Grow(ref PushCap, n);
        Grow(ref Restitution, n); Grow(ref BounceThreshold, n); Grow(ref Approach, n); Grow(ref PatchNormal, n);
        Grow(ref Bound, n); Grow(ref Lower, n); Grow(ref Upper, n); Grow(ref Coefficient, n); Grow(ref NormalStart, n);
        Grow(ref NormalCount, n); Grow(ref CoulombBlock, n); Grow(ref EffortLimit, n); Grow(ref PassMask, n); Grow(ref CoSolveStart, n);
        Grow(ref Side, n); Grow(ref PowerLimit, n); Grow(ref Demand, n); Grow(ref ImpulseCap, n); Grow(ref BalanceShare, n);
        Grow(ref StorePayer, n); Grow(ref ConsumerStart, n); Grow(ref ConsumerCount, n);
        Grow(ref CoSolveCount, n); Grow(ref Key, n); Grow(ref WarmKey, n); Grow(ref ShapeEpochStart, n); Grow(ref ShapeEpochCount, n);
        Grow(ref Order, n);
    }

    /// <summary>Opens a row: a rigid fixed equality row in every pass with its keys; its entries follow through <see cref="AddEntry"/>.</summary>
    public int Add(RowOrderKey key, RowWarmKey warmKey, RowSoftness softness, RowBoundKind bound, RowPasses passes)
    {
        var r = Count++;
        GrowRows(Count);
        EntryStart[r] = Entries; EntryCount[r] = 0; Error[r] = 0f;
        TargetPush[r] = TargetRelax[r] = TargetPostBounce[r] = TargetKick[r] = 0f;
        Softness[r] = softness; Stiffness[r] = 0f; Damping[r] = 0f; Bound[r] = bound;
        Measure[r] = RowMeasure.Linear; PushCap[r] = float.PositiveInfinity;
        Restitution[r] = 0f; BounceThreshold[r] = 0f; Approach[r] = 0f; PatchNormal[r] = Vector3.Zero;
        Lower[r] = float.NegativeInfinity; Upper[r] = float.PositiveInfinity; Coefficient[r] = 0f; EffortLimit[r] = 0f;
        NormalStart[r] = Normals; NormalCount[r] = 0; CoulombBlock[r] = -1; PassMask[r] = passes;
        Side[r] = BudgetSide.TwoSided; PowerLimit[r] = float.PositiveInfinity; Demand[r] = 0f; ImpulseCap[r] = 0f; BalanceShare[r] = 0f;
        StorePayer[r] = -1; ConsumerStart[r] = Consumers; ConsumerCount[r] = 0;
        CoSolveStart[r] = CoSolveEntries; CoSolveCount[r] = 0; Key[r] = key; WarmKey[r] = warmKey;
        ShapeEpochStart[r] = Epochs; ShapeEpochCount[r] = 0;
        return r;
    }

    /// <summary>Appends a dynamic body's entry to the last row opened, and the body to its co-solve key (kept sorted, unique). A body
    /// the row already holds has its Jacobian added to its one entry, so a row holds one entry per body.</summary>
    public void AddEntry(uint body, Vector3 linear, Vector3 angular)
    {
        var r = Count - 1;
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
        var start = CoSolveStart[r]; var count = CoSolveCount[r];
        for (var i = 0; i < count; i++) if (CoSolveBodies[start + i] == body) return;
        Grow(ref CoSolveBodies, CoSolveEntries + 1);
        var at = start + count;
        while (at > start && CoSolveBodies[at - 1] > body) { CoSolveBodies[at] = CoSolveBodies[at - 1]; at--; }
        CoSolveBodies[at] = body;
        CoSolveCount[r]++; CoSolveEntries++;
    }

    /// <summary>Adds <paramref name="normal"/> to the normal-row list of the last row opened, with share <paramref name="share"/>.</summary>
    public void AddNormalRow(int normal, float share)
    {
        Grow(ref NormalRows, Normals + 1);
        Grow(ref NormalShare, Normals + 1);
        NormalShare[Normals] = share;
        NormalRows[Normals++] = normal;
        NormalCount[Count - 1]++;
    }

    /// <summary>The share row <paramref name="r"/>'s normal-row list gives <paramref name="normal"/>; 0 when it does not list it.</summary>
    public float NormalShareOf(int r, int normal)
    {
        for (var i = NormalStart[r]; i < NormalStart[r] + NormalCount[r]; i++) if (NormalRows[i] == normal) return NormalShare[i];
        return 0f;
    }

    /// <summary>Adds one consumer, a payer and the energy its allocation carries (J), to the last row's consumer set.</summary>
    public void AddConsumer(int payer, float energy) => AddConsumer(Count - 1, payer, energy);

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

    /// <summary>Appends one collider <c>shapeEpoch</c> to the last row's warm key.</summary>
    public void AddShapeEpoch(uint epoch)
    {
        Grow(ref ShapeEpochs, Epochs + 1);
        ShapeEpochs[Epochs++] = epoch;
        ShapeEpochCount[Count - 1]++;
    }

    public ReadOnlySpan<uint> CoSolveKey(int r) => CoSolveBodies.AsSpan(CoSolveStart[r], CoSolveCount[r]);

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

    /// <summary>Writes <see cref="Order"/>: the rows in the canonical row order (Physics Core §8).</summary>
    public void Sort()
    {
        for (var r = 0; r < Count; r++) Order[r] = r;
        Ordering.Sort(Order.AsSpan(0, Count), ref _orderSpare, new CanonicalOrder(this));
    }

    private int[] _orderSpare = [];

    private readonly struct CanonicalOrder(RowTable table) : IComparer<int>
    {
        public int Compare(int x, int y) => CanonicalRowOrder.Compare(table, x, y);
    }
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
