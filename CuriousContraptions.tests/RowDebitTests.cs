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
    /// <summary>Relative f32 rounding of a few products; each case's failure differs by a factor of 1.3 or more, or is a nonzero value
    /// where 0 is required.</summary>
    private const float Rounding = 1e-5f;

    private static int Row(RowTable table, RowFamily family, uint body, RowBoundKind bound, float target)
    {
        var r = table.Add(new(family, RowSourceTable.Drives, body, 0, 0, 0), new(RowSourceTable.Drives, body, 0, 0, 0),
            RowSoftness.Rigid, bound, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
        table.EffortLimit[r] = 100f * Step;
        return r;
    }

    // Each charged row records its own charge and debit, and every other row records none (failure excluded: an actuator's or a
    // ContactWork occurrence's debit read from another row, a consumer set's debit missing a payer, or a free or switched-off row
    // reporting a payment). Four free 1 kg bodies: a drive toward 2 m/s paid from a 20 J store; a drive toward 2 m/s paid by two lanes
    // holding 0.01 J and 0.03 J; an unbudgeted equality row to 1 m/s; a drive whose two lanes are spent. The store drive's debit is its
    // store's, the two-lane drive's is its two payers' together, split 1 : 3, each equal to its charge λ·J·v_after; the equality row
    // and the spent drive record 0, while the equality row's committed work is 1 J.
    [Fact]
    public void EachChargedRowRecordsItsOwnDebitAndOtherRowsNone()
    {
        var payers = new LedgerPayers();
        var store = payers.AddStore(20f, 20f);
        var (first, second) = (payers.AddGrant(.01f), payers.AddGrant(.03f));
        var (spentFirst, spentSecond) = (payers.AddGrant(0f), payers.AddGrant(0f));
        var table = new RowTable(); var bodies = new RowBodyTable();
        for (uint body = 1; body <= 4; body++)
            bodies.Add(body, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var stored = Row(table, RowFamily.DriveRow, 1, RowBoundKind.BudgetResolved, 2f);
        table.StorePayer[stored] = store; table.Demand[stored] = 1f;
        var laned = Row(table, RowFamily.DriveRow, 2, RowBoundKind.BudgetResolved, 2f);
        table.AddConsumer(first, .01f); table.AddConsumer(second, .03f);
        var equality = Row(table, RowFamily.JointLock, 3, RowBoundKind.Fixed, 1f);
        var spent = Row(table, RowFamily.DriveRow, 4, RowBoundKind.BudgetResolved, 2f);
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
        Assert.Equal(storedCharge, budgets.RowCharges[stored], storedCharge * Rounding);
        Assert.Equal(payers.Debited[store], budgets.RowDebits[stored]);
        Assert.Equal(storedCharge, budgets.RowDebits[stored], storedCharge * Rounding);

        var lanedCharge = passes.Impulse[laned] * bodies.Velocity[1].X;
        Assert.True(lanedCharge > 0f);
        Assert.Equal(payers.Debited[first] + payers.Debited[second], budgets.RowDebits[laned], lanedCharge * Rounding);
        Assert.Equal(lanedCharge, budgets.RowDebits[laned], lanedCharge * Rounding);
        Assert.Equal(3f * payers.Debited[first], payers.Debited[second], lanedCharge * Rounding);

        Assert.Equal((0f, 0f, 0f, 0f), (budgets.RowCharges[equality], budgets.RowDebits[equality], budgets.RowCharges[spent],
            budgets.RowDebits[spent]));
        Assert.Equal(1f, BudgetResolver.Work(table, bodies, passes.Impulse, equality), Rounding);
        Assert.Equal(storedCharge, BudgetResolver.Work(table, bodies, passes.Impulse, stored), storedCharge * Rounding);
    }

    // A row's payers are one set of any mix of grants and stores, settled together by L8's one charge (coordinator's mixed-payer ruling,
    // 11 December 2026; failure excluded: a store reserved for a row and never debited, the work paid twice, once by each payer, or a
    // mixed row refused). Two free 1 kg bodies, each driven toward 2 m/s with effort 100 N·h: the row under test on body 1, paid by a
    // 0.1 J lane and a 20 J store (its want on the store is what its effort allows beyond the lane, 100 N·h × 2.0001 m/s − 0.1 J), and
    // a store-only drive on body 2 sharing the store (demand 1 each). With the store ample its cap is its effort; its one debit equals
    // its charge and is split over the lane and the store in proportion to their offers, and the store is reserved and debited its part.
    // With a 0.3 J store, short of the two wants (0.317 J and 0.417 J), the store splits by demand, 0.15 J each, whatever the declaration
    // order (the store-only row declared after the mixed row or before it): the mixed row's cap is (0.1 + 0.15) J ÷ 2.0001 m/s and its
    // lane and store debits are the same in both orders (failure excluded: a split or debit that depends on which row came first, or a
    // mixed row's want taking no account of its lane). Controls: the lane alone (cap 0.1 J ÷ 2.0001 m/s) and the store alone (cap its
    // effort). Boundary: an empty store offers nothing, so the row runs on its lane alone with the store reserved and debited nothing.
    [Theory]
    [InlineData(true, true, 20f, false)]
    [InlineData(true, true, .3f, false)]
    [InlineData(true, true, .3f, true)]
    [InlineData(true, false, 20f, false)]
    [InlineData(false, true, 20f, false)]
    [InlineData(true, true, 0f, false)]
    public void ARowsPayersAreOneSetOfGrantsAndStoresSettledTogether(bool lane, bool store, float balance, bool otherFirst)
    {
        const float grantShare = .1f, speed = 2f + DriveLedger.DriveResidual;
        var payers = new LedgerPayers();
        var stored = payers.AddStore(balance, 20f);
        var grant = payers.AddGrant(grantShare);
        var table = new RowTable(); var bodies = new RowBodyTable();
        for (uint body = 1; body <= 2; body++)
            bodies.Add(body, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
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
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);

        var effort = 100f * Step;
        var laneEnergy = lane ? grantShare : 0f;
        var mixedWant = store && balance > 0f ? effort * speed - laneEnergy : 0f;
        var otherWant = balance > 0f ? effort * speed : 0f;
        var demand = (store ? 1f : 0f) + 1f;
        float Share(float want) => mixedWant + otherWant <= balance ? want : MathF.Min(want, balance / demand);
        var share = Share(mixedWant);
        var otherShare = Share(otherWant);
        if (balance > 0f && mixedWant + otherWant > balance && store) Assert.Equal(balance, share + otherShare, balance * Rounding);
        var energy = laneEnergy + share;
        Assert.Equal(share, table.BalanceShare[r], effort * speed * Rounding);
        Assert.Equal(otherShare, table.BalanceShare[other], effort * speed * Rounding);
        Assert.Equal(MathF.Min(effort, energy / speed), table.ImpulseCap[r], effort * Rounding);
        Assert.NotEqual(RowPasses.None, table.PassMask[r]);
        var charge = budgets.RowCharges[r];
        Assert.True(charge > 0f, $"charge {charge} J");
        Assert.Equal(charge, budgets.RowDebits[r], charge * Rounding);
        Assert.Equal(charge * laneEnergy / energy, payers.Debited[grant], charge * Rounding);
        var otherDebit = budgets.RowDebits[other];
        Assert.Equal(otherDebit + charge * share / energy, payers.Debited[stored], charge * Rounding);
        Assert.Equal(otherShare + share, payers.Reserved[stored], effort * speed * Rounding);
    }
}
