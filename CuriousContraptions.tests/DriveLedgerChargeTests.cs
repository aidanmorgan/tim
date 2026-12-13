using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>L8's charge rule through the L8 charge test interface (testing guidance, defined interfaces; epics.md, story
/// ENGINE-ROW-KERNEL, the grant-bounded drive's L8 records, planning inputs (7) and (8), the coordinator rulings of 10 December 2026 and
/// the coordinator's mixed-payer ruling of 11 December 2026): committed substep records built as the record type, each row's payers one
/// set. Every value is the story's or derived from the records' inputs; each failure the story names differs from the expected value by
/// at least 0.02 J, so the f32 tolerance of 2·10⁻⁵ J (a few joules' rounding) decides each case.</summary>
public sealed class DriveLedgerChargeTests
{
    private const float Joules = 2e-5f;
    /// <summary>The records' two payers: a grant and a store (its capacity does not enter the charge).</summary>
    private const int GrantPayer = 0, StorePayer = 1;

    /// <summary>A record and its payer set: the grant alone, the store alone, or the grant and the store with energies 3 : 1.</summary>
    private sealed record Row(LedgerRowKind Kind, float Impulse, float Cap, float Target, float Speed, bool Grant, bool Store);

    private static Row Drive(float impulse, float cap, float target, float speed, bool grant = true, bool store = false) =>
        new(LedgerRowKind.Drive, impulse, cap, target, speed, grant, store);

    private static IEnumerable<LedgerConsumer> Members(Row row) => (row.Grant, row.Store) switch
    {
        (true, true) => [new(GrantPayer, 3f), new(StorePayer, 1f)],
        (true, false) => [new(GrantPayer, 1f)],
        (false, true) => [new(StorePayer, 1f)],
        _ => [],
    };

    /// <summary>Charges <paramref name="rows"/> on a grant holding <paramref name="grant"/> and a store holding <paramref name="store"/>,
    /// each payer's reserved shares those L4 reserved: the other rows' given ones, then each record row's own, split over its set by
    /// energy.</summary>
    private static (LedgerCharge[] Charges, LedgerPayers Payers) Charge(Row[] rows, float grant, float store = 0f, float otherGrant = 0f,
        float otherStore = 0f)
    {
        var payers = new LedgerPayers();
        payers.AddGrant(grant);
        payers.AddStore(store, 1000f);
        payers.Reserved[GrantPayer] = otherGrant; payers.Reserved[StorePayer] = otherStore;
        var members = new List<LedgerConsumer>();
        var records = new LedgerRecord[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var set = Members(rows[i]).ToArray();
            records[i] = new(rows[i].Kind, rows[i].Impulse, rows[i].Cap, rows[i].Target, rows[i].Speed, members.Count, set.Length);
            members.AddRange(set);
            var energy = set.Sum(member => member.Energy);
            foreach (var member in set) payers.Reserved[member.Payer] += DriveLedger.ReservedShare(records[i]) * member.Energy / energy;
        }
        var charges = new LedgerCharge[rows.Length];
        DriveLedger.Charge(records, payers, charges, members.ToArray());
        return (charges, payers);
    }

    // A stopped drive row, λ = λ_cap = 1 N·s, v_t = 2 m/s, committed J·v_after = 2.5 m/s: charged 2.5 J, the work it did. With 3 J of
    // grant it is debited all 2.5 J, beyond its reserved 2.0001 J, with no shortfall; with 2.2 J it is debited 2.2 J, the grant ends at
    // 0 and 0.3 J is short (failure: a debit stopped at the reserved share, 0.4999 J of done work unpaid, or a grant overdrawn).
    [Theory]
    [InlineData(3f, 2.5f, 0f, .5f)]
    [InlineData(2.2f, 2.2f, .3f, 0f)]
    public void AStoppedDriveIsChargedItsWorkAndDebitedWithinItsGrant(float grant, float debit, float shortfall, float left)
    {
        var (charges, payers) = Charge([Drive(1f, 1f, 2f, 2.5f)], grant);
        Assert.Equal(2.5f, charges[0].Charge, Joules);
        Assert.Equal(debit, charges[0].Debit, Joules);
        Assert.Equal(debit, payers.Debited[GrantPayer], Joules);
        Assert.Equal(shortfall, charges[0].Shortfall, Joules);
        Assert.Equal(left, payers.Amount[GrantPayer], Joules);
    }

    // Another row's 0.8 J share reserved from the same 3 J grant: the stopped row's excess draws only on the unreserved
    // 3 − 2.0001 − 0.8 = 0.1999 J, so it is debited 2.2 J with a 0.3 J shortfall, whether the other row is charged its whole share or
    // 0.5 J under it, and in either debit order (failure: 2.5 J debited with no shortfall, the excess drawn on the other row's share;
    // or 2.0001 J with 0.4999 J short, that share subtracted twice; or a result depending on order).
    [Theory]
    [InlineData(1.0001f, false)]
    [InlineData(1.0001f, true)]
    [InlineData(.62506f, false)]
    [InlineData(.62506f, true)]
    public void AStoppedRowsExcessDrawsOnlyOnTheUnreservedAmountInEitherOrder(float otherSpeed, bool otherFirst)
    {
        var stopped = Drive(1f, 1f, 2f, 2.5f);
        var other = Drive(.8f / 1.0001f, .8f / 1.0001f, 1f, otherSpeed);
        var rows = otherFirst ? new[] { other, stopped } : new[] { stopped, other };
        var (charges, _) = Charge(rows, 3f);
        var mine = charges[otherFirst ? 1 : 0];
        Assert.Equal(2.2f, mine.Debit, Joules);
        Assert.Equal(.3f, mine.Shortfall, Joules);
    }

    // Planning input (8) under the mixed-payer ruling: a row paid by a grant and a store is debited once, over its set by energy (3 : 1),
    // each member's part of its excess drawing on its own payer's unreserved amount. The stopped drive (reserved 2.0001 J: 1.500075 J on
    // the grant and 0.500025 J on the store, excess 0.4999 J: 0.374925 J and 0.124975 J) with 0.5 J of grant and 0.1 J of store
    // unreserved: the grant covers its part, 1.875 J debited and 0.125075 J kept, the store only 0.1 J of its part, 0.600025 J debited
    // and left at 0, and
    // 0.024975 J is short (failure: the work paid twice, 2.5 J from each payer or 4.4 J in all; the store overdrawn, 0.625025 J debited;
    // or a split ignoring the energies, 1.25 J from each).
    [Fact]
    public void AMixedPayerSetIsDebitedOnceOverItsMembersByEnergy()
    {
        var (charges, payers) = Charge([Drive(1f, 1f, 2f, 2.5f, grant: true, store: true)], 1.500075f + .5f, .500025f + .1f);
        Assert.Equal(1.875f, payers.Debited[GrantPayer], Joules);
        Assert.Equal(.600025f, payers.Debited[StorePayer], Joules);
        Assert.Equal(2.475025f, charges[0].Debit, Joules);
        Assert.Equal(.024975f, charges[0].Shortfall, Joules);
        Assert.Equal((.125075f, 0f), (payers.Amount[GrantPayer], payers.Amount[StorePayer]), new FloatPairComparer(Joules));
    }

    // Two stopped rows on one 3 J grant share its unreserved 0.1999 J in proportion to their excesses (0.4999 J and 0.2 J): A takes
    // 0.1428 J (debit 2.1429 J, 0.3571 J short) and B 0.0571 J (debit 0.8571 J, 0.1429 J short), in either order, and the grant is
    // debited exactly its 3 J (failure: the first row taking the whole 0.1999 J, A short 0.3 J or 0.4999 J by placement order).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoStoppedRowsShareTheUnreservedAmountByTheirExcesses(bool bFirst)
    {
        var a = Drive(1f, 1f, 2f, 2.5f);
        var b = Drive(.8f / 1.0001f, .8f / 1.0001f, 1f, 1.2501f);
        var (charges, payers) = Charge(bFirst ? [b, a] : [a, b], 3f);
        var (ca, cb) = bFirst ? (charges[1], charges[0]) : (charges[0], charges[1]);
        // The story rounds B's excess to 0.2 J; its inputs give 0.8 ÷ 1.0001 × 1.2501 − 0.8 = 0.19998 J, so the expected takes are
        // derived from the inputs: A 2.142884 J debited and 0.357116 J short, B 0.857116 J and 0.142864 J.
        var excessA = 2.5f - 2.0001f;
        var excessB = .8f / 1.0001f * 1.2501f - .8f;
        var pool = 3f - 2.0001f - .8f;
        var takeA = pool * excessA / (excessA + excessB);
        var takeB = pool * excessB / (excessA + excessB);
        Assert.Equal(2.0001f + takeA, ca.Debit, Joules);
        Assert.Equal(excessA - takeA, ca.Shortfall, Joules);
        Assert.Equal(.8f + takeB, cb.Debit, Joules);
        Assert.Equal(excessB - takeB, cb.Shortfall, Joules);
        Assert.Equal(0f, payers.Amount[GrantPayer], Joules);
    }

    // A mixed row takes part in each of its payers' splits with its member's part of its excess (coordinator rulings of 10 and
    // 11 December 2026): with 0.5 J of a grant and 0.2 J of a store unreserved, stopped rows X (grant and store 3 : 1, excess 0.4999 J:
    // 0.374925 J on the grant, 0.124975 J on the store), Y (grant only, excess 0.3 J) and Z (store only, excess 0.1 J): the grant's
    // 0.5 J splits X 0.27775 J and Y 0.22225 J, the store's 0.2 J X 0.11110 J and Z 0.08890 J, so X is short 0.11105 J, Y 0.07775 J
    // and Z 0.01110 J, in either debit order, and each payer is debited exactly what it held (failure: X taking its whole excess from
    // the grant and starving Y; the store overdrawn; or a split that depends on which row is debited first).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMixedRowTakesPartInEachOfItsPayersSplits(bool reversed)
    {
        var x = Drive(1f, 1f, 2f, 2.5f, grant: true, store: true);
        var y = Drive(1f, 1f, 2f, 2.3001f, grant: true, store: false);
        var z = Drive(1f, 1f, 2f, 2.1001f, grant: false, store: true);
        Row[] rows = reversed ? [z, y, x] : [x, y, z];
        var grant = .75f * 2.0001f + 2.0001f + .5f;
        var store = .25f * 2.0001f + 2.0001f + .2f;
        var (charges, payers) = Charge(rows, grant, store);
        LedgerCharge Of(Row row) => charges[Array.IndexOf(rows, row)];
        float xGrant = .75f * .4999f, xStore = .25f * .4999f;
        var takeXGrant = .5f * xGrant / (xGrant + .3f);
        var takeXStore = .2f * xStore / (xStore + .1f);
        Assert.Equal(.4999f - takeXGrant - takeXStore, Of(x).Shortfall, Joules);
        Assert.Equal(.3f - (.5f - takeXGrant), Of(y).Shortfall, Joules);
        Assert.Equal(.1f - (.2f - takeXStore), Of(z).Shortfall, Joules);
        Assert.Equal(grant, payers.Debited[GrantPayer], Joules);
        Assert.Equal(store, payers.Debited[StorePayer], Joules);
        Assert.Equal((0f, 0f), (payers.Amount[GrantPayer], payers.Amount[StorePayer]), new FloatPairComparer(Joules));
    }

    // A braking record, λ_cap = 1 N·s, v_t = 0.5 m/s, λ = −1 N·s and J·v_after = 2.0 m/s, is charged −2.0 J and debits nothing (failure:
    // a braking charge clipped to −0.5 J, or a braking drive refilling its store).
    [Fact]
    public void ABrakingRowIsChargedItsNegativeWorkAndRefillsNothing()
    {
        var (charges, payers) = Charge([Drive(-1f, 1f, .5f, 2f, grant: false, store: true)], 0f, 5f);
        Assert.Equal(-2f, charges[0].Charge, Joules);
        Assert.Equal(0f, charges[0].Debit);
        Assert.Equal(0f, payers.Amount[GrantPayer]);
        Assert.Equal(5f, payers.Amount[StorePayer]);
    }

    // A holding row (v_t = 0) and a release row are debited only above their allowance |λ|·ε_v (failure: a holding drive's
    // residual-level charges draining its store): λ = 2 N·s at J·v_after = 5·10⁻⁵ m/s, under ε_v, debits nothing; at 1 m/s it debits
    // 2 − 2·10⁻⁴ J. A drive with v_t ≠ 0 at the same residual speed is debited its whole charge (control).
    [Theory]
    [InlineData((int)LedgerRowKind.Holding, 5e-5f, 0f)]
    [InlineData((int)LedgerRowKind.Release, 5e-5f, 0f)]
    [InlineData((int)LedgerRowKind.Holding, 1f, 1.9998f)]
    [InlineData((int)LedgerRowKind.Drive, 5e-5f, 1e-4f)]
    public void HoldingAndReleaseRowsAreDebitedOnlyAboveTheirAllowance(int kindValue, float speed, float debit)
    {
        var kind = (LedgerRowKind)kindValue;
        var target = kind == LedgerRowKind.Holding ? 0f : 1f;
        var (charges, payers) = Charge([new(kind, 2f, 2f, target, speed, false, true)], 0f, 10f);
        Assert.Equal(debit, charges[0].Debit, 1e-6f);
        Assert.Equal(debit, payers.Debited[StorePayer], 1e-6f);
    }

    /// <summary>A stopped rotary capture's record (Multi-Domain §4, one mechanism): λ = λ_cap = 1 N·m·s toward Ω = 2 rad/s, committed
    /// at 2.5 rad/s, so it is charged 2.5 J against a reserved share of 2.0001 J, its payer set the slice
    /// [<paramref name="start"/>, <paramref name="start"/> + <paramref name="count"/>) of the members passed with it.</summary>
    private static LedgerRecord Capture(int start, int count) => new(LedgerRowKind.Drive, 1f, 1f, 2f, 2.5f, start, count);

    // A capture's excess over its reserved share draws on each of its driving sources' payers' unreserved amounts, in proportion to its
    // consumers' energies, in which each source's allocations to its other receivers count as reserved (Multi-Domain §4, Payment;
    // failure excluded: done work left unpaid as a shortfall while its sources hold it, or a capture's excess drawn on the joules a
    // source allocated to its other receivers). Two driving sources' payers, energies 3 : 1, the share reserved 1.500075 J and
    // 0.500025 J and the 0.4999 J excess split 0.374925 J and 0.124975 J. With 3 J in each, both parts are covered: 1.875 J and
    // 0.625 J debited, no shortfall. With the first payer at 1.6 J, 0.05 J of it reserved for its other receivers, it covers only
    // 0.049925 J: debited 1.55 J, keeping exactly its other receivers' 0.05 J, and 0.325 J is short.
    [Theory]
    [InlineData(3f, 0f, 1.875f, 0f, 1.125f)]
    [InlineData(1.6f, .05f, 1.55f, .325f, .05f)]
    public void ACapturesExcessDrawsOnItsSourcesUnreservedAmountsByEnergy(float firstAmount, float otherReceivers, float firstDebit,
        float shortfall, float firstLeft)
    {
        var payers = new LedgerPayers();
        payers.AddGrant(firstAmount); payers.AddGrant(3f);
        LedgerConsumer[] consumers = [new(0, 3f), new(1, 1f)];
        var row = Capture(0, 2);
        payers.Reserved[0] = otherReceivers + .75f * DriveLedger.ReservedShare(row);
        payers.Reserved[1] = .25f * DriveLedger.ReservedShare(row);
        var charges = new LedgerCharge[1];
        DriveLedger.Charge([row], payers, charges, consumers);
        Assert.Equal(2.5f, charges[0].Charge, Joules);
        Assert.Equal(firstDebit, payers.Debited[0], Joules);
        Assert.Equal(.625f, payers.Debited[1], Joules);
        Assert.Equal(shortfall, charges[0].Shortfall, Joules);
        Assert.Equal(firstLeft, payers.Amount[0], Joules);
    }

    // A capture takes part in its payer's excess split with the other stopped rows on it, by excess and in either order (Multi-Domain
    // §1 drive ledger, planning input (7); failure excluded: a capture paid or left short by its place in the debit order, or settled
    // outside the payer's split). The capture (one consumer, excess 0.4999 J) and the second row of
    // TwoStoppedRowsShareTheUnreservedAmountByTheirExcesses (excess 0.19998 J) on one 3 J grant share its unreserved 0.1999 J as those
    // two drives do there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACaptureSharesItsPayersUnreservedAmountWithOtherStoppedRows(bool driveFirst)
    {
        var payers = new LedgerPayers();
        payers.AddGrant(3f);
        var capture = Capture(0, 1);
        var drive = new LedgerRecord(LedgerRowKind.Drive, .8f / 1.0001f, .8f / 1.0001f, 1f, 1.2501f, 1, 1);
        payers.Reserved[GrantPayer] = DriveLedger.ReservedShare(capture) + DriveLedger.ReservedShare(drive);
        LedgerRecord[] rows = driveFirst ? [drive, capture] : [capture, drive];
        var charges = new LedgerCharge[2];
        DriveLedger.Charge(rows, payers, charges, [new LedgerConsumer(GrantPayer, 1f), new LedgerConsumer(GrantPayer, 1f)]);
        var (mine, other) = driveFirst ? (charges[1], charges[0]) : (charges[0], charges[1]);
        var excessCapture = 2.5f - 2.0001f;
        var excessDrive = .8f / 1.0001f * 1.2501f - .8f;
        var pool = 3f - 2.0001f - .8f;
        var takeCapture = pool * excessCapture / (excessCapture + excessDrive);
        var takeDrive = pool * excessDrive / (excessCapture + excessDrive);
        Assert.Equal(excessCapture - takeCapture, mine.Shortfall, Joules);
        Assert.Equal(.8f + takeDrive, other.Debit, Joules);
        Assert.Equal(excessDrive - takeDrive, other.Shortfall, Joules);
        Assert.Equal(2.0001f + takeCapture, mine.Debit, Joules);
        Assert.Equal(0f, payers.Amount[GrantPayer], Joules);
    }

    private sealed class FloatPairComparer(float tolerance) : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) x, (float, float) y) =>
            MathF.Abs(x.Item1 - y.Item1) <= tolerance && MathF.Abs(x.Item2 - y.Item2) <= tolerance;

        public int GetHashCode((float, float) obj) => 0;
    }
}
