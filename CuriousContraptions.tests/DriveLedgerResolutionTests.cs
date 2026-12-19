using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The drive ledger's L4 resolution (Multi-Domain §1, drive ledger) on built tables, each an owner exception (owner ruling,
/// 18 December 2026, "Keep tests; C decides code") stated in its case: a store paying drives, a branch no Run reaches. The Run cases of
/// the ledger are
/// <c>DriveLedgerGrantTests</c>, <c>DriveRequestSplitTests</c> (an ample source's whole-request grants included),
/// <c>RevoluteDriveTests</c>, <c>RotaryCaptureRowTests</c> (a negative-target capture bound by its energy term, and a capture's reserved
/// share split over its sources' stores by their offers, included) and <c>RotaryAirflowRuntimeTests</c>.</summary>
public sealed class DriveLedgerResolutionTests
{
    private const float Step = 1f / 480f;
    /// <summary>ε_v, the drive residual: 10⁻⁴ m/s or rad/s (Physics Core, Solver Annex box rows; Multi-Domain §1, drive ledger).</summary>
    private const float Epsilon = 1e-4f;
    /// <summary>Relative tolerance of a cap or share: each case's nearest failure misses by 25 % or more (an equal split of a store
    /// where 2 : 1 is due), so 1 % sits well inside half of it.</summary>
    private const float Relative = .01f;

    /// <summary>A two-sided budgeted drive row of drive <paramref name="source"/> on body <paramref name="body"/>'s x axis: target
    /// <paramref name="target"/>, effort limit <paramref name="effort"/> (N·s), paid from <paramref name="store"/> with
    /// <paramref name="demand"/>.</summary>
    private static int Budgeted(RowTable table, ulong source, float target, float effort, int store, float demand, uint body = 1)
    {
        var r = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, source, 0, 0, 0), new(RowSourceTable.Drives, source, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.BudgetResolved,
            RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
        table.EffortLimit[r] = effort; table.Side[r] = BudgetSide.TwoSided; table.StorePayer[r] = store;
        table.Demand[r] = demand;
        return r;
    }

    // Drives sharing a store's balance split it by demand when it cannot cover their wants (Multi-Domain §1, drive ledger; failure
    // excluded: one drive draining a shared store first, or an equal split, 1/2 each where 2/3 and 1/3 are due). Two drives toward
    // 1 m/s, each wanting its effort 10 N·h, demands 2 and 1, on a store of capacity 10 J holding 0.006 J (below their 0.0417 J of
    // wants): asserted as relations, their caps stand in the ratio of their declared demands, 2 : 1, and together buy the whole balance
    // at their 1 m/s target, (cap_A + cap_B) × (1 + ε_v) = 0.006 J (predicted shares 0.004 J and 0.002 J). Failure: an equal split,
    // ratio 1; one drive draining the store first, ratio unbounded (the other's cap 0); either misses the 2 by half or more. Control: a
    // store holding 10 J caps each at its declared effort.
    // Owner exception (owner ruling, 18 December 2026, "Keep tests; C decides code"): kept on a built table because no Run reaches the
    // store branch of BudgetResolver.Resolve. StorePayer is set only at FiniteWorkAdmission.cs:114 and ContactRowAssembly.cs:200, for
    // the two release families Resolve skips (BudgetResolver.cs:60-61). Sub-slice C decides whether the store-paid drive branch is
    // deleted; if it is, this test goes with it (deferred-work.md#store-paid-drive-branch).
    [Theory]
    [InlineData(.006f, false)]
    [InlineData(10f, true)]
    public void DrivesOnOneStoreSplitItsBalanceByDemand(float balance, bool ample)
    {
        const float demandA = 2f, demandB = 1f, target = 1f, effort = 10f * Step;
        var payers = new LedgerPayers();
        var store = payers.AddStore(balance, 10f);
        var table = new RowTable();
        var a = Budgeted(table, 1, target, effort, store, demandA);
        var b = Budgeted(table, 2, target, effort, store, demandB, body: 2);
        new BudgetResolver().Resolve(table, payers, Step);
        if (ample)
        {
            Assert.Equal(effort, table.ImpulseCap[a], effort * Relative);
            Assert.Equal(effort, table.ImpulseCap[b], effort * Relative);
            return;
        }
        Assert.Equal(demandA / demandB, table.ImpulseCap[a] / table.ImpulseCap[b], demandA / demandB * Relative);
        Assert.Equal(balance, (table.ImpulseCap[a] + table.ImpulseCap[b]) * (target + Epsilon), balance * Relative);
    }

    // An admitted FiniteWorkActuator release reserves its full shot before any other row (Multi-Domain §1, reservation order; failure
    // excluded: a drive spending the charge a launch was admitted on). A release toward 6 m/s and a drive toward 1 m/s on one 4 J store:
    // the release takes the whole 4 J, so the drive, finding no payable balance left, is held to a {0, 0} bound. Control: without the
    // release the drive is bound at its declared effort, 10 N·h. The release's own reservation of the whole balance before the store's
    // other payees is asserted on a Run (AirflowSupplyIntegrationTests.DiscreteReleasePrecedesSharedContinuousJouleAllocation).
    // Owner exception for the drive half (owner ruling, 18 December 2026, "Keep tests; C decides code"): kept on a built table because no
    // Run reaches the store branch of BudgetResolver.Resolve. StorePayer is set only at FiniteWorkAdmission.cs:114 and
    // ContactRowAssembly.cs:200, for the two release families Resolve skips (BudgetResolver.cs:60-61). Sub-slice C decides whether the
    // store-paid drive branch is deleted; if it is, this test goes with it (deferred-work.md#store-paid-drive-branch).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives(bool release)
    {
        var payers = new LedgerPayers();
        var store = payers.AddStore(4f, 4f);
        var table = new RowTable();
        var drive = Budgeted(table, 1, 1f, 10f * Step, store, 1f, body: 2);
        table.Sort();
        if (release)
        {
            var results = new FiniteWorkRequestResult[1];
            var shots = new float[1];
            ChamberSample[] regions = [new(ChamberPhase.Seated, 1, Vector3.Zero, 9, false, Vector3.Zero, Vector3.UnitX, 0f)];
            FiniteWorkRequest[] requests = [new(7, 0, 0, store, 6f, FiniteWorkClearance.Clear)];
            FiniteWorkAdmission.Admit(payers, new ChamberDepartures(), regions, requests, results, shots);
            FiniteWorkAdmission.AddRows(table, regions, requests, results, shots);
            Assert.Equal(FiniteWorkRequestResult.Fired, results[0]);
        }
        new BudgetResolver().Resolve(table, payers, Step);
        if (!release)
        {
            Assert.Equal(10f * Step, table.Upper[drive], 10f * Step * Relative);
            return;
        }
        Assert.Equal((0f, 0f), (table.Lower[drive], table.Upper[drive]));
    }
}
