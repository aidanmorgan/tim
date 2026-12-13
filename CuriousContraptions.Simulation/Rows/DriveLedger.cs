namespace CuriousContraptions.Simulation.Rows;

/// <summary>The drive ledger's debit rule a budgeted row follows (Multi-Domain §1, drive ledger): a drive (v_t ≠ 0) is debited its
/// whole positive charge; a holding row (v_t = 0) and a release row (a <c>ContactWork</c> or <c>FiniteWorkActuator</c> release) only the
/// part of it above their allowance |λ|·ε_v.</summary>
internal enum LedgerRowKind : byte
{
    Drive,
    Holding,
    Release,
}

/// <summary>One budgeted row of a committed substep record (the L8 charge test interface's input): its kind, committed impulse λ (its
/// total over the substep's passes after Push), cap λ_cap, target speed v_t, committed row speed J·v_after at the read point, and its
/// payer set (Multi-Domain §1, drive ledger, <a href="../../docs/design/multi-domain-simulation.md#drive-payers">payers</a>), a start
/// and a count into the members passed with the records: any mix of grant lanes, a capture's sources' payers and a store, each with
/// the energy it offers the row.</summary>
internal readonly record struct LedgerRecord(LedgerRowKind Kind, float Impulse, float ImpulseCap, float TargetSpeed, float CommittedSpeed,
    int PayerStart, int PayerCount);

/// <summary>One member of a row's payer set (Multi-Domain §1, drive ledger): its payer and the energy it offers the row this substep
/// (J): a grant lane's substep share G_sub, a capture's driving source's allocation energy A_c,s·u_s, or a store's balance share
/// B_share. The row's reserved share, debit and excess are split over its members in proportion to these energies.</summary>
internal readonly record struct LedgerConsumer(int Payer, float Energy);

/// <summary>One row's result: its charge λ·J·v_after (signed, never clipped), its shortfall, the part of its debit no payer could cover
/// (J), and <see cref="Debit"/>, the row's debit (J) summed over its payer set's members, which an actuator's last debit, a
/// <c>ContactWork</c> occurrence's debit and the world's store and source payments read; each member's part is its payer's
/// <see cref="LedgerPayers.Debited"/>.</summary>
internal readonly record struct LedgerCharge(float Charge, float Shortfall, float Debit);

/// <summary>L8's charge and debit (Multi-Domain §1, drive ledger; Physics Core §8 stop rule), one rule for every payer set. Every row is
/// charged the actual work of the returned state, λ·J·v_after. Its debit up to its reserved share λ_cap·(|v_t| + ε_v) is always
/// covered, since L4 reserved that share within its payers; the part above it, which only a solve ended by the stop rule (or a
/// <c>Declared</c> budgeted row's exact re-solve) leaves, draws only on each payer's unreserved amount, fixed when L4 reserved the
/// substep's shares (the payer's amount less every share reserved from it). A row's debit and excess are split over its payer set's
/// members in proportion to their energies; each member's part of the excess takes part in its payer's split, where the substep's
/// stopped rows share that payer's unreserved amount in proportion to their excesses on it, each taking at most its own; each member's
/// payer is debited its part of the covered debit plus its take. Neither debit order nor island order decides who is paid. What no
/// payer covers is the row's shortfall. A negative charge (braking) refills nothing.</summary>
internal static class DriveLedger
{
    /// <summary>ε_v, the drive residual (m/s or rad/s).</summary>
    public const float DriveResidual = 1e-4f;

    /// <summary>The reserved share λ_cap·(|v_t| + ε_v) of a row whose target speed is not zero; a holding row reserves none.</summary>
    public static float ReservedShare(in LedgerRecord row) =>
        row.Kind == LedgerRowKind.Holding ? 0f : row.ImpulseCap * (MathF.Abs(row.TargetSpeed) + DriveResidual);

    /// <summary>The part of the row's positive charge its payers are debited: the whole of it for a drive, the part above |λ|·ε_v for a
    /// holding or release row.</summary>
    public static float Debitable(in LedgerRecord row)
    {
        var charge = row.Impulse * row.CommittedSpeed;
        var allowance = row.Kind == LedgerRowKind.Drive ? 0f : MathF.Abs(row.Impulse) * DriveResidual;
        return MathF.Max(0f, charge - allowance);
    }

    /// <summary>Charges and debits one substep's rows, once per substep. Each payer's unreserved amount is its amount less
    /// <see cref="LedgerPayers.Reserved"/>, every share L4 reserved from it this substep (these rows' and any other's), clamped at zero.
    /// Adds each member's debit to its payer's <see cref="LedgerPayers.Debited"/> and lowers its amount by it. A row's payer set is its
    /// slice of <paramref name="members"/>.</summary>
    public static void Charge(ReadOnlySpan<LedgerRecord> rows, LedgerPayers payers, Span<LedgerCharge> charges,
        ReadOnlySpan<LedgerConsumer> members)
    {
        var pool = payers.Pool(); var excessOf = payers.Excess();
        for (var p = 0; p < payers.Count; p++)
        {
            pool[p] = MathF.Max(0f, payers.Amount[p] - payers.Reserved[p]);
            excessOf[p] = 0f;
        }
        foreach (var row in rows)
        {
            var excess = MathF.Max(0f, Debitable(row) - ReservedShare(row));
            var set = members.Slice(row.PayerStart, row.PayerCount);
            var energy = Energy(set);
            if (energy > 0f) foreach (var member in set) excessOf[member.Payer] += excess * (member.Energy / energy);
        }
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var debitable = Debitable(row);
            var share = ReservedShare(row);
            var excess = MathF.Max(0f, debitable - share);
            var set = members.Slice(row.PayerStart, row.PayerCount);
            var covered = MathF.Min(debitable, share);
            var taken = Pay(set, covered, excess, payers, pool, excessOf);
            charges[i] = new(row.Impulse * row.CommittedSpeed, excess - taken, Energy(set) > 0f ? covered + taken : 0f);
        }
    }

    /// <summary>A row's debits: each member's payer is debited its energy's part of <paramref name="covered"/> (the debit within the
    /// reserved share) plus its take of that payer's unreserved amount for the same part of <paramref name="excess"/>. Returns the
    /// takes' sum, the part of the excess the payers covered.</summary>
    private static float Pay(ReadOnlySpan<LedgerConsumer> set, float covered, float excess, LedgerPayers payers,
        ReadOnlySpan<float> pool, ReadOnlySpan<float> excessOf)
    {
        var energy = Energy(set);
        if (!(energy > 0f)) return 0f;
        var taken = 0f;
        foreach (var member in set)
        {
            var part = member.Energy / energy;
            var take = Take(excess * part, excessOf[member.Payer], pool[member.Payer]);
            taken += take;
            Debit(payers, member.Payer, covered * part + take);
        }
        return taken;
    }

    /// <summary>A payer set's energy, its members' offers summed (J).</summary>
    public static float Energy(ReadOnlySpan<LedgerConsumer> set)
    {
        var energy = 0f;
        foreach (var member in set) energy += member.Energy;
        return energy;
    }

    private static void Debit(LedgerPayers payers, int payer, float debit)
    {
        payers.Debited[payer] += debit;
        payers.Amount[payer] = MathF.Max(0f, payers.Amount[payer] - debit);
    }

    /// <summary>A stopped row's take of a payer's unreserved amount: its whole excess when the stopped rows' excesses fit, otherwise
    /// its share in proportion to its excess.</summary>
    private static float Take(float excess, float totalExcess, float pool) =>
        excess <= 0f ? 0f : totalExcess <= pool ? excess : pool * (excess / totalExcess);
}
