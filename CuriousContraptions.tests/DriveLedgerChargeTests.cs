using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>L8's charge rule (Multi-Domain §1, drive ledger) through the L8 charge test interface: committed substep records built as
/// the record type, each row's payers one set, its reserved shares given as the literals L4 would reserve. The class has two cases,
/// each a condition no compiled Run produces. The first is stopped rows with chosen excesses on payer sets that include a store: only a
/// solve ended by the stop rule leaves a row's charge above its reserved share, and no delivered declaration pays a drive from a store.
/// The second is a holding row's positive charge above its allowance by a chosen amount: a held brake's creep leaves at most
/// microjoules above it (<c>RevoluteDriveTests.ASuppliedDriveWithZeroTargetSpeedHoldsItsShaftAsABrake</c>).
/// The Run cases of the same ledger are <c>DriveLedgerGrantTests</c>, <c>DriveRequestSplitTests</c> (a drive's one charge split over
/// two batteries by their ratings included), <c>RotaryAirflowRuntimeTests</c> and <c>AirflowSupplyIntegrationTests</c>.</summary>
public sealed class DriveLedgerChargeTests
{
    /// <summary>The records' two payers: a grant and a store (its capacity does not enter the charge).</summary>
    private const int GrantPayer = 0, StorePayer = 1;

    /// <summary>One record: its kind, impulse λ, work, and its payer set, each member's payer, offered energy and the part of the row's
    /// reserved share L4 reserved from it.</summary>
    private sealed record Row(LedgerRowKind Kind, float Impulse, float Work, (int Payer, float Energy, float Reserved)[] Members);

    /// <summary>A drive record, λ = λ_cap = 1 N·s toward v_t = 2 m/s, committed at <paramref name="speed"/>: its work is 1 N·s × speed.</summary>
    private static Row Drive(float speed, params (int Payer, float Energy, float Reserved)[] members) =>
        new(LedgerRowKind.Drive, 1f, 1f * speed, members);

    /// <summary>Charges <paramref name="rows"/> on a grant holding <paramref name="grant"/> and a store holding <paramref name="store"/>,
    /// each payer's reserved amount the sum of its members' given reserved parts; the grant also holds
    /// <paramref name="reservedElsewhere"/> J reserved for a row outside these records, added to its amount and its reserved amount.</summary>
    private static (LedgerCharge[] Charges, LedgerPayers Payers) Charge(Row[] rows, float grant, float store, float reservedElsewhere = 0f)
    {
        var payers = new LedgerPayers();
        payers.AddGrant(grant + reservedElsewhere);
        payers.AddStore(store, 1000f);
        payers.Reserved[GrantPayer] += reservedElsewhere;
        var members = new List<LedgerConsumer>();
        var records = new LedgerRecord[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            records[i] = new(row.Kind, row.Impulse, row.Work, row.Members.Sum(member => member.Reserved), members.Count, row.Members.Length);
            foreach (var (payer, energy, reserved) in row.Members)
            {
                members.Add(new(payer, energy));
                payers.Reserved[payer] += reserved;
            }
        }
        var charges = new LedgerCharge[rows.Length];
        DriveLedger.Charge(records, payers, charges, members.ToArray());
        return (charges, payers);
    }

    // The three-row grant-and-store record (epics :4611, the grant-bounded drive's L8 records, planning inputs (7) and (8); coordinator
    // rulings of 10 and 11 December 2026). Each drive reserves λ_cap × (v_t + ε_v) = 1 N·s × (2 + 10⁻⁴) m/s = 2.0001 J, X's split over
    // its grant and store 3 : 1 by energy (1.500075 J and 0.500025 J). With 0.5 J of the grant and 0.2 J of the store unreserved, the
    // stopped rows X (grant and store, excess 0.4999 J: 0.374925 J on the grant, 0.124975 J on the store), Y (grant only, excess 0.3 J)
    // and Z (store only, excess 0.1 J) share each payer's unreserved amount by their excesses on it. Asserted as relations, in either
    // debit order: each payer is debited exactly what it held (its declared amount, leaving 0); every joule charged is debited or
    // reported short (Σ λ·v = Σ debits + Σ shortfalls); and X is short on each payer at that payer's own rate, the shortfall per joule of
    // excess of the row it alone pays (Y on the grant, Z on the store), weighted by X's declared 3 : 1 offers:
    // short_X = excess_X × (¾ × short_Y ÷ excess_Y + ¼ × short_Z ÷ excess_Z), each excess the record's λ·v less its reserved share.
    // Predicted: the grant's 0.5 J splits X 0.27775 J and Y 0.22225 J, the store's 0.2 J X 0.11110 J and Z 0.08890 J, so X is short
    // 0.11105 J, Y 0.07775 J and Z 0.01110 J. Failure: X taking its whole excess from the grant (Y short 0.1125 J, Z 0, X 0.1874 J against
    // the relation's 0.1406 J, and the store left about 0.1 J undebited); a split by debit order (X short 0 against the relation's 0.25 J
    // when debited first, or 0.1999 J against 0 when last); the store overdrawn. The nearest gap, 0.047 J, puts the 0.005 J tolerance
    // inside half of it.
    //
    // Under-share (planning input (7)): a fourth grant-paid row W, reserved 2.0001 J and charged only 1.5001 J, 0.5 J under its share,
    // with its share added to the grant: X, Y and Z are short what they are short without W (equivalence), since the excess draws only on
    // the amount left unreserved, not on W's unspent share (failure: a pool computed from debits instead of reservations hands Y W's
    // 0.5 J, Y short 0, not 0.07775 J).
    //
    // Another row's reservation: the grant also holds 0.3 J reserved for a row outside these records (a share L4 reserved this substep
    // for a row charged elsewhere): X, Y and Z are short what they are short without it (equivalence) and the grant keeps that declared
    // 0.3 J. Failure: a pool computed only from these records' own reservations hands X and Y that 0.3 J, so the grant's 0.8 J covers
    // their 0.674925 J of excess: Y short 0, not 0.07775 J, X 0.0139 J, not 0.11105 J, and the grant left 0.125 J, not 0.3 J; each gap
    // is more than twice the 0.005 J tolerance.
    //
    // Kept on a built record (D9, test-quality-cleanup A): X's and Z's store members need a store-paid drive, which no delivered
    // declaration produces, and chosen excesses need a solve ended by the stop rule, which no compiled Run sets to a chosen value.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMixedRowTakesPartInEachOfItsPayersSplits(bool reversed)
    {
        const float joules = .005f;
        var x = Drive(2.5f, (GrantPayer, 3f, 1.500075f), (StorePayer, 1f, .500025f));
        var y = Drive(2.3001f, (GrantPayer, 1f, 2.0001f));
        var z = Drive(2.1001f, (StorePayer, 1f, 2.0001f));
        const float grant = 1.500075f + 2.0001f + .5f, store = .500025f + 2.0001f + .2f;
        Row[] rows = reversed ? [z, y, x] : [x, y, z];
        var (charges, payers) = Charge(rows, grant, store);
        LedgerCharge Of(Row row) => charges[Array.IndexOf(rows, row)];
        static float Excess(Row row) => row.Work - row.Members.Sum(member => member.Reserved);
        var charged = rows.Sum(row => row.Work);
        Assert.Equal(charged, payers.Debited[GrantPayer] + payers.Debited[StorePayer] + rows.Sum(row => Of(row).Shortfall), joules);
        Assert.Equal(grant, payers.Debited[GrantPayer], joules);
        Assert.Equal(store, payers.Debited[StorePayer], joules);
        Assert.Equal(0f, payers.Amount[GrantPayer], joules);
        Assert.Equal(0f, payers.Amount[StorePayer], joules);
        var offers = x.Members.Sum(member => member.Energy);
        var grantOffer = x.Members.Single(member => member.Payer == GrantPayer).Energy / offers;
        var storeOffer = x.Members.Single(member => member.Payer == StorePayer).Energy / offers;
        var mixedShort = Excess(x) * (grantOffer * Of(y).Shortfall / Excess(y) + storeOffer * Of(z).Shortfall / Excess(z));
        Assert.Equal(mixedShort, Of(x).Shortfall, joules);

        var w = Drive(1.5001f, (GrantPayer, 1f, 2.0001f));
        Row[] underShare = reversed ? [w, z, y, x] : [x, y, z, w];
        var (withW, _) = Charge(underShare, grant + 2.0001f, store);
        LedgerCharge Under(Row row) => withW[Array.IndexOf(underShare, row)];
        Assert.Equal(Of(x).Shortfall, Under(x).Shortfall, joules);
        Assert.Equal(Of(y).Shortfall, Under(y).Shortfall, joules);
        Assert.Equal(Of(z).Shortfall, Under(z).Shortfall, joules);

        var (withOther, otherPayers) = Charge(rows, grant, store, reservedElsewhere: .3f);
        LedgerCharge Other(Row row) => withOther[Array.IndexOf(rows, row)];
        Assert.Equal(Of(x).Shortfall, Other(x).Shortfall, joules);
        Assert.Equal(Of(y).Shortfall, Other(y).Shortfall, joules);
        Assert.Equal(Of(z).Shortfall, Other(z).Shortfall, joules);
        Assert.Equal(.3f, otherPayers.Amount[GrantPayer], joules);
    }

    // A holding row (v_t = 0) is debited only the part of its positive charge above its allowance |λ|·ε_v (Multi-Domain §1, drive
    // ledger; ε_v = 10⁻⁴ m/s, Physics Core, Solver Annex box rows). The record is scaled so that the allowance is a visible part of the
    // charge: λ = λ_cap = 5000 N·s committed at 4·10⁻⁴ m/s is charged 2.0 J with an allowance of 5000 N·s × 10⁻⁴ m/s = 0.5 J, so it is
    // debited 1.5 J. Its excess over its reserved share (none for a holding row) is drawn on the store's unreserved amount: the 15 J
    // store less the drive's and the release's 5.5 J shares leaves 4.0 J, which covers the 1.5 J, so the row takes its whole excess (the
    // branch where the stopped rows' excesses fit). A release row (a ContactWork or FiniteWorkActuator release) of the same impulse and
    // 2.0 J of work is debited all of it, as a drive is; one whose work, 0.25 J at 5·10⁻⁵ m/s, lies within the allowance is a shot
    // something holds and costs nothing. Failure: the holding row's allowance not taken off, 2.0 J; the release's taken off, 1.5 J, 0.5 J
    // given away; the held shot debited, 0.25 J; the holding row's fitting excess taken as nothing, 0 J, or as the whole unreserved
    // 4.0 J (the proportional branch taken although the excess fits); the drive given the allowance, 1.5 J.
    // The nearest gap, 0.5 J (the allowance itself, a game-scale energy, for example 0.1 kg lifted 0.5 m), puts the 0.1 J tolerance
    // inside half of it. The impulse is scaled to 5000 N·s so that the allowance |λ|·10⁻⁴ m/s is that visible: at a real release's
    // impulse (37 N·s for a full shot of the Cannonball) it is under 4 mJ of 114 J. The brake Run
    // (RevoluteDriveTests.ASuppliedDriveWithZeroTargetSpeedHoldsItsShaftAsABrake) asserts the allowance's gameplay outcome, a held
    // brake not draining its battery (at most 0.01 J a tick); its creeping brake's charge above the allowance is microjoules, so that
    // Run cannot tell this arithmetic. Kept on a built record (T0, test-quality-cleanup A): no compiled Run sets a holding row's charge
    // above its allowance to a chosen amount; only a solve ended by the stop rule, or a held brake's creep of microjoules, leaves one.
    // Asserted as relations: the drive and the release are debited their record's own work, and the holding row that less its
    // allowance |λ|·ε_v (ε_v the declared drive residual).
    [Fact]
    public void AHoldingRowIsDebitedAboveItsAllowanceAndAReleaseWholeUnlessItIsHeld()
    {
        const float joules = .1f, impulse = 5000f, speed = 4e-4f, residual = 1e-4f;
        Row holding = new(LedgerRowKind.Holding, impulse, impulse * speed, [(StorePayer, 1f, 0f)]);
        Row release = new(LedgerRowKind.Release, impulse, impulse * speed, [(StorePayer, 1f, 5.5f)]);
        Row drive = new(LedgerRowKind.Drive, impulse, impulse * speed, [(StorePayer, 1f, 5.5f)]);
        Row held = new(LedgerRowKind.Release, impulse, impulse * .5f * residual, [(StorePayer, 1f, 0f)]);
        var (charges, _) = Charge([holding, release, drive, held], 0f, 15f);
        var allowance = impulse * residual;
        Assert.Equal(impulse * speed, charges[2].Debit, joules);
        Assert.Equal(impulse * speed, charges[1].Debit, joules);
        Assert.Equal(0f, charges[3].Debit);
        Assert.Equal(charges[2].Debit - allowance, charges[0].Debit, joules);
    }
}
