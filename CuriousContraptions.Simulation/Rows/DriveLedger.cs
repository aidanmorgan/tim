namespace CuriousContraptions.Simulation.Rows;

/// <summary>The drive ledger's debit rule a budgeted row follows (Multi-Domain §1, drive ledger): a drive (v_t ≠ 0) is debited its
/// whole positive charge; a holding row (v_t = 0) only the part of it above its allowance |λ|·ε_v; a release row (a <c>ContactWork</c> or
/// <c>FiniteWorkActuator</c> release) its whole charge, unless that lies within its allowance.</summary>
internal enum LedgerRowKind : byte
{
    Drive,
    Holding,
    Release,
}

/// <summary>One budgeted row of a committed substep record (the L8 charge test interface's input): its kind, committed impulse λ (its
/// total over the substep's passes after Push), work (J, its charge: λ·J·v_after at the read point, or a release's
/// <see cref="ReleaseWork"/>), reserved share (J, what was reserved for it within its payers), and its
/// payer set (Multi-Domain §1, drive ledger, <a href="../../docs/design/multi-domain-simulation.md#drive-payers">payers</a>), a start
/// and a count into the members passed with the records: any mix of grant lanes, a capture's sources' payers and a store, each with
/// the energy it offers the row.</summary>
internal readonly record struct LedgerRecord(LedgerRowKind Kind, float Impulse, float Work, float ReservedShare,
    int PayerStart, int PayerCount);

/// <summary>One member of a row's payer set (Multi-Domain §1, drive ledger): its payer and the energy it offers the row this substep
/// (J): a grant lane's substep share G_sub, a capture's driving source's allocation energy A_c,s·u_s, or a store's balance share
/// B_share. The row's reserved share, debit and excess are split over its members in proportion to these energies.</summary>
internal readonly record struct LedgerConsumer(int Payer, float Energy);

/// <summary>One row's result: its charge, the record's work (signed, never clipped), its shortfall, the part of its debit no payer could cover
/// (J), and <see cref="Debit"/>, the row's debit (J) summed over its payer set's members, which an actuator's last debit, a
/// <c>ContactWork</c> occurrence's debit and the world's store and source payments read; each member's part is its payer's
/// <see cref="LedgerPayers.Debited"/>.</summary>
internal readonly record struct LedgerCharge(float Charge, float Shortfall, float Debit);

/// <summary>L8's charge and debit (Multi-Domain §1, drive ledger; Physics Core §8 stop rule), one rule for every payer set. Every row is
/// charged its record's work. Its debit up to its reserved share is always covered, since that share was reserved within its payers; the
/// part above it, which only a solve ended by the stop rule (or a <c>Declared</c> budgeted row's exact re-solve), or another row pushing
/// a release's body along in the same solve, leaves, draws only on each payer's unreserved amount, fixed when L4 reserved the
/// substep's shares (the payer's amount less every share reserved from it). A row's debit and excess are split over its payer set's
/// members in proportion to their energies; each member's part of the excess takes part in its payer's split, where the substep's
/// stopped rows share that payer's unreserved amount in proportion to their excesses on it, each taking at most its own; each member's
/// payer is debited its part of the covered debit plus its take. Neither debit order nor island order decides who is paid. What no
/// payer covers is the row's shortfall. A negative charge (braking) refills nothing.</summary>
internal static class DriveLedger
{
    /// <summary>ε_v, the drive residual (m/s or rad/s).</summary>
    public const float DriveResidual = 1e-4f;

    /// <summary>The part of the row's positive charge its payers are debited: the whole of it for a drive, the part above |λ|·ε_v for a
    /// holding row, and for a release the whole of it, or nothing when it is within |λ|·ε_v (a shot something holds).</summary>
    public static float Debitable(in LedgerRecord row)
    {
        var allowance = MathF.Abs(row.Impulse) * DriveResidual;
        return row.Kind switch
        {
            LedgerRowKind.Holding => MathF.Max(0f, row.Work - allowance),
            LedgerRowKind.Release => row.Work > allowance ? row.Work : 0f,
            _ => MathF.Max(0f, row.Work),
        };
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
            var excess = MathF.Max(0f, Debitable(row) - row.ReservedShare);
            var set = members.Slice(row.PayerStart, row.PayerCount);
            var energy = Energy(set);
            if (energy > 0f) foreach (var member in set) excessOf[member.Payer] += excess * (member.Energy / energy);
        }
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var debitable = Debitable(row);
            var excess = MathF.Max(0f, debitable - row.ReservedShare);
            var set = members.Slice(row.PayerStart, row.PayerCount);
            var covered = MathF.Min(debitable, row.ReservedShare);
            var taken = Pay(set, covered, excess, payers, pool, excessOf);
            charges[i] = new(row.Work, excess - taken, Energy(set) > 0f ? covered + taken : 0f);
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
