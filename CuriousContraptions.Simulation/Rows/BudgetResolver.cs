using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The drive ledger's two ends in a substep (Multi-Domain §1, drive ledger; Physics Core §4 steps 3 and 8): L4's resolution of
/// every <c>BudgetResolved</c> row's cap λ_cap and bounds in the ledger's reservation order, and L8's charge of the committed state.
/// <list type="bullet">
/// <item>Reservation order: each admitted <c>FiniteWorkActuator</c> release reserves its full shot, the whole balance its store has
/// left, as its request is admitted at the head of L2S (<see cref="ReserveShot"/>, called by <see cref="FiniteWorkAdmission"/> in
/// canonical request order); then the airflow step's sources share what their stores have left; then every other budgeted row
/// reserves its share here. A <c>ContactWork</c> release is resolved by the Kick pass's split instead.</item>
/// <item>A row's payers are one set: its consumer set (a drive's grant lanes, each with its substep share G_sub, or a capture's driving
/// sources' payers, each with its allocation's energy) and its store payer, if it names one, whose offer L4 resolves as the row's
/// balance share B_share (<see cref="RowTable.BalanceShare"/>). A row whose payers deliver nothing (no consumer whose payer delivers, a
/// grant with a positive share or a store passing the payable test, and no store payer passing the payable test on the balance the
/// reservations before it left), or whose cap this substep resolves to 0, has the cap 0 (<see cref="Unpaid"/>): a row bounded on both
/// sides by its cap has no active row and stays in the table with no pass, so it still joins its bodies' island; a row bounded on its
/// target's side only (a rotary capture) keeps its resisting side open and still brakes. A holding row (v_t = 0) whose payers deliver
/// keeps the bound F_max·h and reserves
/// nothing; its store offers the balance left.</item>
/// <item>Any other row's cap is λ_cap = min(F_max·h, P_max·h/|v_t|, E/(|v_t| + ε_v)), never negative, E its payer set's energy, the
/// consumers' energies E_c plus B_share. Its want on its store is what its effort and power terms allow beyond E_c,
/// max(0, min(F_max·h, P_max·h/|v_t|)·(|v_t| + ε_v) − E_c); B_share is that want when the store's balance left covers every want on
/// it, and otherwise the balance left split in proportion to demand, at most its want; a store failing the payable test offers 0. Its
/// reserved share λ_cap·(|v_t| + ε_v) is reserved from its members in proportion to their energies.</item>
/// <item>A release's cap is the push whose work is its share of its store (<see cref="ReleaseWork"/>), and that share is its reserved
/// share.</item>
/// <item>L8 charges each active row λ·J·v_after at the committed velocities, a release its <see cref="ReleaseWork"/>, and debits it
/// over its payer set by <see cref="DriveLedger.Charge"/>, the one rule for every mix of payers. Each shortfall is recorded in the
/// solver diagnostics read.</item>
/// </list></summary>
internal sealed class BudgetResolver
{
    private float[] _bound = [], _want = [], _wantSum = [], _demandSum = [], _left = [];
    private LedgerRecord[] _records = [];
    private LedgerCharge[] _charges = [];
    private LedgerConsumer[] _members = [];
    private int[] _recordRow = [];
    private float[] _rowCharge = [], _rowDebit = [];
    private int _slots;

    /// <summary>Each row's charge (J) at the last <see cref="Charge"/>, λ·J·v_after or a release's work, indexed by table row; 0 for a row
    /// L8 did not charge (not budgeted, or with no pass).</summary>
    public ReadOnlySpan<float> RowCharges => _rowCharge.AsSpan(0, _slots);

    /// <summary>Each row's debit (J) at the last <see cref="Charge"/>, indexed by table row: what its payers paid for it, which an
    /// actuator's last debit, a <c>ContactWork</c> occurrence's debit and the world's store and source payments read (L8); 0 for a row
    /// L8 did not charge.</summary>
    public ReadOnlySpan<float> RowDebits => _rowDebit.AsSpan(0, _slots);

    /// <summary>L4: resolves every budgeted row of <paramref name="table"/> against <paramref name="payers"/> for a substep of
    /// <paramref name="step"/> s, writing its cap, its bounds, its balance share and the payers' reserved shares.</summary>
    public void Resolve(RowTable table, LedgerPayers payers, float step)
    {
        Grow(ref _bound, table.SlotCount); Grow(ref _want, table.SlotCount);
        Grow(ref _wantSum, payers.Count); Grow(ref _demandSum, payers.Count); Grow(ref _left, payers.Count);
        Array.Clear(_wantSum, 0, payers.Count); Array.Clear(_demandSum, 0, payers.Count);
        foreach (var r in table.Rows)
        {
            _bound[r] = -1f; _want[r] = -1f;
            if (table.Bound[r] != RowBoundKind.BudgetResolved || table.Key[r].Family is RowFamily.FiniteWorkActuatorRelease
                or RowFamily.ContactWorkRelease) continue;
            if (!Delivers(table, payers, r)) { Unpaid(table, r); continue; }
            var store = table.StorePayer[r];
            var storePays = store >= 0 && payers.Delivers(store, Unreserved(payers, store));
            var target = MathF.Abs(table.TargetRelax[r]);
            if (target == 0f)
            {
                table.BalanceShare[r] = storePays ? Unreserved(payers, store) : 0f;
                SetCap(table, r, table.EffortLimit[r]);
                continue;
            }
            var bound = MathF.Max(0f, MathF.Min(table.EffortLimit[r], table.PowerLimit[r] * step / target));
            _bound[r] = bound;
            if (!storePays) continue;
            _want[r] = MathF.Max(0f, bound * (target + DriveLedger.DriveResidual) - ConsumerEnergy(table, r));
            _wantSum[store] += _want[r];
            _demandSum[store] += table.Demand[r];
        }
        for (var p = 0; p < payers.Count; p++) _left[p] = Unreserved(payers, p);
        foreach (var r in table.Rows)
        {
            if (_bound[r] < 0f) continue;
            var speed = MathF.Abs(table.TargetRelax[r]) + DriveLedger.DriveResidual;
            var store = table.StorePayer[r];
            var share = 0f;
            if (_want[r] >= 0f)
                share = _wantSum[store] <= _left[store] ? _want[r]
                    : MathF.Min(_want[r], _demandSum[store] > 0f ? _left[store] * (table.Demand[r] / _demandSum[store]) : 0f);
            table.BalanceShare[r] = share;
            var energy = ConsumerEnergy(table, r) + share;
            var cap = MathF.Min(_bound[r], energy / speed);
            if (!(cap > 0f)) { Unpaid(table, r); continue; }
            SetCap(table, r, cap);
            Reserve(table, payers, r, cap * speed, energy);
        }
    }

    /// <summary>The reservation of an admitted <c>FiniteWorkActuator</c> release's full shot (Multi-Domain §1, drive ledger, first in
    /// the store's reservation order): the whole balance <paramref name="store"/> has left after the reservations before it, reserved
    /// and returned (J).</summary>
    public static float ReserveShot(LedgerPayers payers, int store)
    {
        var left = Unreserved(payers, store);
        payers.Reserved[store] += left;
        return left;
    }

    /// <summary>L7's kick split (Physics Core §5.6 item 5; Multi-Domain §1 contact work): once per substep, after every restitution
    /// group's PostBounce, each store's admitted kick rows (<paramref name="kicks"/>, with their effective masses in
    /// <paramref name="masses"/> and their row speeds at the Kick pass's start in <paramref name="speeds"/>) split the balance its
    /// earlier reservations left in proportion to demand, the work of reaching the target (<see cref="ReleaseWork.ToReach"/>), each cap
    /// <see cref="ReleaseWork.HeldPush"/> times the push whose work on a free row is its share (<see cref="ReleaseWork.Impulse"/>), bound
    /// [0, λ_cap], its share reserved as its balance share; the Kick pass finds the push within that bound that the share pays for.
    /// A store failing the payable test on that balance (inert, or holding less than its minimum payable work) adds no kick: its rows
    /// leave every pass and are charged nothing. A chamber release takes no part in the split: its share is the full shot its admission
    /// reserved (<see cref="ReserveShot"/>).</summary>
    public void ResolveKicks(RowTable table, LedgerPayers payers, ReadOnlySpan<int> kicks, ReadOnlySpan<float> masses,
        ReadOnlySpan<float> speeds)
    {
        Grow(ref _want, kicks.Length); Grow(ref _demandSum, payers.Count); Grow(ref _left, payers.Count);
        Array.Clear(_demandSum, 0, payers.Count);
        for (var p = 0; p < payers.Count; p++) _left[p] = Unreserved(payers, p);
        for (var i = 0; i < kicks.Length; i++)
        {
            if (IsShot(table, kicks[i])) continue;
            _want[i] = ReleaseWork.ToReach(table.TargetKick[kicks[i]], masses[i], speeds[i]);
            if (table.StorePayer[kicks[i]] >= 0) _demandSum[table.StorePayer[kicks[i]]] += _want[i];
        }
        for (var i = 0; i < kicks.Length; i++)
        {
            var r = kicks[i]; var store = table.StorePayer[r];
            if (IsShot(table, r))
            {
                SetCap(table, r, ReleaseWork.HeldPush * ReleaseWork.Impulse(table.BalanceShare[r], masses[i], speeds[i]));
                continue;
            }
            if (store < 0 || !payers.Delivers(store, _left[store])) { Deactivate(table, r); continue; }
            var share = _demandSum[store] > 0f ? _left[store] * (_want[i] / _demandSum[store]) : 0f;
            SetCap(table, r, ReleaseWork.HeldPush * ReleaseWork.Impulse(share, masses[i], speeds[i]));
            table.BalanceShare[r] = share;
            payers.Reserved[store] += share;
        }
    }

    /// <summary>L8: charges every active budgeted row of <paramref name="table"/> its work, a release's <paramref name="releaseWorks"/>
    /// (<see cref="SubstepPasses.ReleaseWorks"/>), any other row's committed impulse (<paramref name="impulses"/>) times its row speed at
    /// the committed velocities of <paramref name="bodies"/>; debits its payer set (its consumers, then its store payer with its balance
    /// share) and records each shortfall in <paramref name="diagnostics"/>.</summary>
    public void Charge(RowTable table, RowBodyTable bodies, ReadOnlySpan<float> impulses, ReadOnlySpan<float> releaseWorks,
        LedgerPayers payers, SolverDiagnostics diagnostics)
    {
        var count = 0; var members = 0;
        _slots = table.SlotCount;
        Grow(ref _rowCharge, _slots); Grow(ref _rowDebit, _slots);
        Array.Clear(_rowCharge, 0, _slots); Array.Clear(_rowDebit, 0, _slots);
        Grow(ref _records, table.RowCount); Grow(ref _recordRow, table.RowCount); Grow(ref _charges, table.RowCount);
        Grow(ref _members, table.Consumers + table.RowCount);
        foreach (var r in table.Rows)
        {
            if (table.Bound[r] != RowBoundKind.BudgetResolved || table.PassMask[r] == RowPasses.None) continue;
            var start = members;
            for (var c = table.ConsumerStart[r]; c < table.ConsumerStart[r] + table.ConsumerCount[r]; c++) _members[members++] = table.Consumer[c];
            if (table.StorePayer[r] >= 0) _members[members++] = new(table.StorePayer[r], table.BalanceShare[r]);
            _records[count] = IsRelease(table, r)
                ? new(LedgerRowKind.Release, impulses[r], releaseWorks[r], table.BalanceShare[r], start, members - start)
                : new(table.TargetRelax[r] == 0f ? LedgerRowKind.Holding : LedgerRowKind.Drive, impulses[r], Work(table, bodies, impulses, r),
                    DriveShare(table, r), start, members - start);
            _recordRow[count++] = r;
        }
        DriveLedger.Charge(_records.AsSpan(0, count), payers, _charges.AsSpan(0, count), _members.AsSpan(0, members));
        for (var i = 0; i < count; i++)
        {
            _rowCharge[_recordRow[i]] = _charges[i].Charge;
            _rowDebit[_recordRow[i]] = _charges[i].Debit;
            if (_charges[i].Shortfall > 0f) diagnostics.RecordShortfall(table.WarmKey[_recordRow[i]], _charges[i].Shortfall);
        }
    }

    /// <summary>A release row, charged by <see cref="ReleaseWork"/>: a <c>ContactWork</c> or <c>FiniteWorkActuator</c> release.</summary>
    public static bool IsRelease(RowTable table, int r) =>
        table.Key[r].Family is RowFamily.ContactWorkRelease or RowFamily.FiniteWorkActuatorRelease;

    /// <summary>A chamber release row, whose store reserved its full shot at admission.</summary>
    private static bool IsShot(RowTable table, int r) => table.Key[r].Family == RowFamily.FiniteWorkActuatorRelease;

    /// <summary>The reserved share λ_cap·(|v_t| + ε_v) of a row that is not a release; a holding row (v_t = 0) reserves none.</summary>
    private static float DriveShare(RowTable table, int r) => table.TargetRelax[r] == 0f ? 0f
        : table.ImpulseCap[r] * (MathF.Abs(table.TargetRelax[r]) + DriveLedger.DriveResidual);

    /// <summary>A row's effective mass 1/K, K = Σ J M⁻¹ Jᵀ over its entries, its bodies free of every other row; 0 for a row that joins no
    /// dynamic body.</summary>
    public static float EffectiveMass(RowTable table, RowBodyTable bodies, int r)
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

    /// <summary>Row <paramref name="r"/>'s work in the committed state, λ·J·v_after (J), for any row: <paramref name="impulses"/> its
    /// committed impulses and <paramref name="bodies"/> the committed velocities. The shaft allowance reads it on the shaft-paid row.</summary>
    public static float Work(RowTable table, RowBodyTable bodies, ReadOnlySpan<float> impulses, int r) =>
        impulses[r] * RowSpeed(table, bodies, bodies.Velocity, bodies.Spin, r);

    /// <summary>Row <paramref name="r"/>'s velocity J·v at <paramref name="velocity"/> and <paramref name="spin"/>, indexed as
    /// <paramref name="bodies"/> (for a contact normal row, positive separating). The row's work reads it at the committed velocities;
    /// a contact point's end-of-substep gap reads it at the velocities L7 integrated with, a first-order prediction: exact for
    /// translation; the angular term uses the spin before the midpoint turn (GyroscopicStep.Turn applies ω+½hω̇), an O(h²) difference
    /// of the same order as the linear prediction's own error for a rotating point (R29).</summary>
    public static float RowSpeed(RowTable table, RowBodyTable bodies, ReadOnlySpan<Vector3> velocity, ReadOnlySpan<Vector3> spin, int r)
    {
        var speed = 0f;
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            var i = bodies.IndexOf(table.EntryBody[e]);
            speed += Vector3.Dot(table.EntryTranslation[e], velocity[i]) + Vector3.Dot(table.EntryAngular[e], spin[i]);
        }
        return speed;
    }

    /// <summary>Payer <paramref name="p"/>'s amount less every share reserved from it this substep, never negative: what the reservations
    /// before a row leave it.</summary>
    public static float Unreserved(LedgerPayers payers, int p) => MathF.Max(0f, payers.Amount[p] - payers.Reserved[p]);

    private static float ConsumerEnergy(RowTable table, int r) =>
        DriveLedger.Energy(table.Consumer.AsSpan(table.ConsumerStart[r], table.ConsumerCount[r]));

    /// <summary>Whether the row's payers deliver: a consumer whose payer delivers with what the reservations before it left (a grant
    /// with a positive share, a store passing the payable test), or a store payer whose balance left passes the payable test.</summary>
    private static bool Delivers(RowTable table, LedgerPayers payers, int r)
    {
        for (var c = table.ConsumerStart[r]; c < table.ConsumerStart[r] + table.ConsumerCount[r]; c++)
            if (payers.Delivers(table.Consumer[c].Payer, Unreserved(payers, table.Consumer[c].Payer))) return true;
        var store = table.StorePayer[r];
        return store >= 0 && payers.Delivers(store, Unreserved(payers, store));
    }

    /// <summary>Reserves <paramref name="share"/> from the row's payer set in proportion to its members' energies,
    /// <paramref name="energy"/> their sum.</summary>
    private static void Reserve(RowTable table, LedgerPayers payers, int r, float share, float energy)
    {
        for (var c = table.ConsumerStart[r]; c < table.ConsumerStart[r] + table.ConsumerCount[r]; c++)
            payers.Reserved[table.Consumer[c].Payer] += share * (table.Consumer[c].Energy / energy);
        if (table.StorePayer[r] >= 0) payers.Reserved[table.StorePayer[r]] += share * (table.BalanceShare[r] / energy);
    }

    /// <summary>Writes the row's cap and its bounds by its sides: ±λ_cap; λ_cap on its target's side with the other open; or [0, λ_cap].</summary>
    public static void SetCap(RowTable table, int r, float cap)
    {
        cap = MathF.Max(0f, cap);
        table.ImpulseCap[r] = cap;
        switch (table.Side[r])
        {
            case BudgetSide.TwoSided:
                table.Lower[r] = -cap; table.Upper[r] = cap;
                break;
            case BudgetSide.TargetSide:
                var positive = table.TargetRelax[r] >= 0f;
                table.Lower[r] = positive ? float.NegativeInfinity : -cap;
                table.Upper[r] = positive ? cap : float.PositiveInfinity;
                break;
            default:
                table.Lower[r] = 0f; table.Upper[r] = cap;
                break;
        }
    }

    /// <summary>A row whose payers deliver nothing has the cap 0. A row bounded on both sides by its cap then has no active row; a
    /// <see cref="BudgetSide.TargetSide"/> row keeps its active row with its resisting side open, since only its target's side is
    /// paid.</summary>
    private static void Unpaid(RowTable table, int r)
    {
        table.BalanceShare[r] = 0f;
        if (table.Side[r] == BudgetSide.TargetSide) SetCap(table, r, 0f);
        else Deactivate(table, r);
    }

    /// <summary>A row whose payers deliver nothing has no active row: no pass admits it and its bound is {0, 0}.</summary>
    private static void Deactivate(RowTable table, int r)
    {
        table.PassMask[r] = RowPasses.None;
        table.Lower[r] = 0f; table.Upper[r] = 0f; table.ImpulseCap[r] = 0f;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
}
