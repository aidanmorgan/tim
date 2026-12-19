using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>L8's per-row record (Multi-Domain §1, drive ledger; Physics Core §4 step 8) through the solver kernel and L8 charge test
/// interfaces on a built table: <see cref="BudgetResolver.RowDebits"/> and <see cref="BudgetResolver.RowCharges"/>, the columns an
/// actuator's last debit, a <c>ContactWork</c> occurrence's debit and the world's store and source payments read, and
/// <see cref="BudgetResolver.Work"/>, any row's committed work, which the shaft allowance reads.</summary>
public sealed class RowDebitTests
{
    private const float Step = 1f / 480f;
    /// <summary>Relative tolerance of a charge, debit, share or cap: each case's failure differs by 20 % or more (such as a store split
    /// by order, 0.3 J where 0.15 J is due), or is a nonzero value where 0 is required, so 1 % sits well inside half of it.</summary>
    private const float Relative = .01f;

    private static int Row(RowTable table, RowFamily family, uint body, RowBoundKind bound, float target)
    {
        var r = table.Add(new(family, RowSourceTable.Drives, body, 0, 0, 0), new(RowSourceTable.Drives, body, 0, 0, 0),
            RowSoftness.Rigid, bound, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
        table.EffortLimit[r] = 100f * Step;
        return r;
    }

    // A charged row records its own charge and debit, and a row that pays nothing records none (failure excluded: a store-paid drive's
    // debit read from another row or missing its store's, or a switched-off row reporting a payment). Two free 1 kg bodies: a drive
    // toward 2 m/s paid from a 20 J store, and a drive toward 2 m/s whose two lanes are spent. The store drive's debit is its store's
    // and equal to its charge λ·J·v_after, which is also its committed work; the spent drive records 0.
    // Owner exception for the store-paid row: the owner ruled on 18 December 2026 that the store-paid branch's tests stay ("Keep tests;
    // C decides code"), and the coordinator applied that ruling to this test's store-paid row; the owner was told and did not object.
    // The row stays on a built table because no Run reaches the store branch of BudgetResolver.Resolve: StorePayer is set only at
    // FiniteWorkAdmission.cs:114 and ContactRowAssembly.cs:200, for the two release families Resolve skips (BudgetResolver.cs:60-61).
    // Sub-slice C decides whether the store-paid drive branch is deleted; if it is, the store-paid row goes with it
    // (deferred-work.md#store-paid-drive-branch).
    // The spent-lane row is handed to the code slice law-harness-supply-per-tick (owner ruling, 19 December 2026, "Hand both to
    // harness slice"): that slice proves it on a Run and deletes it, or deletes it with its unreachable case
    // (deferred-work.md#law-harness-supply-per-tick).
    [Fact]
    public void EachChargedRowRecordsItsOwnDebitAndOtherRowsNone()
    {
        var payers = new LedgerPayers();
        var store = payers.AddStore(20f, 20f);
        var (spentFirst, spentSecond) = (payers.AddGrant(0f), payers.AddGrant(0f));
        var table = new RowTable(); var bodies = new RowBodyTable();
        for (uint body = 1; body <= 2; body++)
            bodies.Add(body, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var stored = Row(table, RowFamily.DriveRow, 1, RowBoundKind.BudgetResolved, 2f);
        table.StorePayer[stored] = store; table.Demand[stored] = 1f;
        var spent = Row(table, RowFamily.DriveRow, 2, RowBoundKind.BudgetResolved, 2f);
        table.AddConsumer(spentFirst, 0f); table.AddConsumer(spentSecond, 0f);
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);

        var storedCharge = passes.Impulse[stored] * bodies.Velocity[0].X;
        Assert.True(storedCharge > 0f);
        Assert.Equal(storedCharge, budgets.RowCharges[stored], storedCharge * Relative);
        Assert.Equal(payers.Debited[store], budgets.RowDebits[stored]);
        Assert.Equal(storedCharge, budgets.RowDebits[stored], storedCharge * Relative);
        Assert.Equal(storedCharge, BudgetResolver.Work(table, bodies, passes.Impulse, stored), storedCharge * Relative);

        Assert.Equal((0f, 0f), (budgets.RowCharges[spent], budgets.RowDebits[spent]));
    }

    // A row's payers are one set of any mix of grants and stores, resolved together by L4 (coordinator's mixed-payer ruling,
    // 11 December 2026; failure excluded: a store not reserved for a row it pays, or a mixed row refused). Two free 1 kg bodies, each
    // driven toward 2 m/s with effort 100 N·h: the row under test on body 1, paid by a
    // 0.1 J lane and a 20 J store (its want on the store is what its effort allows beyond the lane, 100 N·h × 2.0001 m/s − 0.1 J), and
    // a store-only drive on body 2 sharing the store (demand 1 each). With the store ample its cap is its effort, and the store is
    // reserved its part.
    // With a 0.3 J store, short of the two wants (0.317 J and 0.417 J), the store splits by demand, 0.15 J each, whatever the declaration
    // order (the store-only row declared after the mixed row or before it): the mixed row's cap is (0.1 + 0.15) J ÷ 2.0001 m/s in both
    // orders (failure excluded: a split that depends on which row came first, or a
    // mixed row's want taking no account of its lane). Controls: the lane alone (cap 0.1 J ÷ 2.0001 m/s) and the store alone (cap its
    // effort). Boundary: an empty store offers nothing, so the row runs on its lane alone with the store reserved nothing.
    // Owner exception (owner ruling, 18 December 2026, "Keep tests; C decides code"): every row declares a store-paid drive, kept on a
    // built table because no Run reaches the store branch of BudgetResolver.Resolve. StorePayer is set only at
    // FiniteWorkAdmission.cs:114 and ContactRowAssembly.cs:200, for the two release families Resolve skips (BudgetResolver.cs:60-61).
    // Sub-slice C decides whether the store-paid drive branch is deleted; if it is, this test goes with it
    // (deferred-work.md#store-paid-drive-branch).
    //
    // Asserted as relations on the observed shares and caps (ε_v = 10⁻⁴ m/s, Physics Core, Solver Annex box rows): each row's cap buys
    // exactly what its payers offer at its 2 m/s target, cap × (2 + ε_v) = lane offer + balance share; with the store ample the
    // store-only row's cap is its declared effort, and so is the mixed row's, whose lane offer plus share is the store-only row's whole
    // share (the lane counted in its want); with the 0.3 J store the two shares are equal (equal demands) and together the whole balance;
    // a row with no store, or an empty store, has share 0. Predicted (a drive's want at its effort 100 N·h × 2.0001 m/s = 0.41669 J):
    // ample with the lane, shares 0.31669 and 0.41669 J, cap 0.20833 N·s; the 0.3 J store, 0.15 J each, cap 0.12499 N·s; lane alone, 0
    // and 0.41669 J, cap 0.05000 N·s; store alone, 0.41669 J each; empty store, shares 0, cap 0.05000 N·s. Failure: a split by order
    // (one row 0.3 J, the other 0), a want ignoring the lane (share 0.41669 J, so lane plus share 0.51669 J against the effort's
    // 0.41669 J), or the lane not counted in the cap (0.15 J bought where 0.25 J is offered); each gap is more than twice the 1 % tolerance.
    //
    // L8's settlement of a row's one debit over its payers in proportion to their offers is asserted on the Run
    // DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings (a drive's one charge split 2 : 1 over two
    // batteries by their ratings, neither split equally nor paid twice).
    [Theory]
    [InlineData(true, true, 20f, false)]
    [InlineData(true, true, .3f, false)]
    [InlineData(true, true, .3f, true)]
    [InlineData(true, false, 20f, false)]
    [InlineData(false, true, 20f, false)]
    [InlineData(true, true, 0f, false)]
    public void ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether(bool lane, bool store, float balance, bool otherFirst)
    {
        const float grantShare = .1f, target = 2f, residual = 1e-4f, effort = 100f * Step, want = effort * (target + residual);
        var payers = new LedgerPayers();
        var stored = payers.AddStore(balance, 20f);
        var grant = payers.AddGrant(grantShare);
        var table = new RowTable();
        int Other()
        {
            var o = Row(table, RowFamily.DriveRow, 2, RowBoundKind.BudgetResolved, 2f);
            table.StorePayer[o] = stored; table.Demand[o] = 1f;
            return o;
        }
        var other = otherFirst ? Other() : -1;
        var r = Row(table, RowFamily.DriveRow, 1, RowBoundKind.BudgetResolved, 2f);
        if (lane) table.AddConsumer(grant, grantShare);
        if (store) { table.StorePayer[r] = stored; table.Demand[r] = 1f; }
        if (!otherFirst) other = Other();
        table.Sort();
        new BudgetResolver().Resolve(table, payers, Step);

        var offer = lane ? grantShare : 0f;
        var share = table.BalanceShare[r];
        var otherShare = table.BalanceShare[other];
        Assert.Equal(offer + share, table.ImpulseCap[r] * (target + residual), want * Relative);
        Assert.Equal(otherShare, table.ImpulseCap[other] * (target + residual), want * Relative);
        if (balance == 0f)
            Assert.Equal((0f, 0f), (share, otherShare));
        else if (!store)
            Assert.Equal(0f, share);
        if (balance >= 2f * want)
        {
            Assert.Equal(effort, table.ImpulseCap[other], effort * Relative);
            if (store)
            {
                Assert.Equal(effort, table.ImpulseCap[r], effort * Relative);
                Assert.Equal(otherShare, offer + share, want * Relative);
            }
        }
        else if (balance > 0f)
        {
            Assert.Equal(otherShare, share, want * Relative);
            Assert.Equal(balance, share + otherShare, want * Relative);
        }
        Assert.Equal(otherShare + share, payers.Reserved[stored], want * Relative);
    }
}
