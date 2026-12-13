using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The drive ledger's per-substep payers (<see cref="LedgerProvision"/>; Multi-Domain §1, drive request and drive ledger)
/// through the solver kernel and L8 charge test interfaces on built tables: the payer table each substep opens (stores at their store
/// handles, then each granted lane's substep share), the lanes' grant payers each drive row holds as its consumer set, and the tick's
/// debits that bound G_rem. The grants themselves are the request lanes' shares of the source reservation, which the cutover wires.</summary>
public sealed class LedgerProvisionTests
{
    private const float Step = 1f / 480f;
    private const int Substeps = 4;
    private const ulong DriveA = 1UL << 32, DriveB = (1UL << 32) | 1, DriveC = (1UL << 32) | 2;
    /// <summary>Relative f32 rounding of a few sums and quotients; the cases' failures differ by a factor of 2 or more.</summary>
    private const float Rounding = 1e-5f;

    private static int DriveRow(RowTable table, ulong drive, uint body)
    {
        var r = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, drive, 0, 0, 0), new(RowSourceTable.Drives, drive, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = 2f;
        table.EffortLimit[r] = 100f * Step;
        return r;
    }

    private static LedgerConsumer[] Consumers(RowTable table, int r) =>
        table.Consumer.AsSpan(table.ConsumerStart[r], table.ConsumerCount[r]).ToArray();

    // Each substep's payer table holds every store at its store handle, then each granted lane's substep share in (drive, source)
    // order, and each drive row holds its own drive's lanes (failure excluded: a drive paid from another drive's grant or from a share
    // set by the order grants were given, a store found at the wrong index by a consumer set or release that names its handle, or a
    // drive with no grant this tick still driving). Stores of 5 J (capacity 10 J) and 2 J (capacity 4 J); drive A granted 1/120 J on
    // source 0, drive B 0.5/120 J on source 0 and 0.25/120 J on source 1, given in either order; drive C granted nothing. A's row holds
    // one payer of (1/120)/4 J, B's two of (0.5/120)/4 J and (0.25/120)/4 J, and C's none, so L4 gives it no active row while A and B
    // are active.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSubstepsPayersHoldEveryStoreAtItsHandleThenEachGrantedDrivesShare(bool reverse)
    {
        var provision = new LedgerProvision();
        provision.BeginTick();
        if (reverse)
        {
            provision.Grant(DriveB, 1, .25f / 120f); provision.Grant(DriveB, 0, .5f / 120f); provision.Grant(DriveA, 0, 1f / 120f);
        }
        else { provision.Grant(DriveA, 0, 1f / 120f); provision.Grant(DriveB, 0, .5f / 120f); provision.Grant(DriveB, 1, .25f / 120f); }
        var payers = new LedgerPayers();
        provision.Open(payers, [5f, 2f], [10f, 4f], Substeps);
        Assert.Equal((LedgerPayerKind.Store, 5f, 10f, LedgerPayerKind.Store, 2f, 4f),
            (payers.Kind[0], payers.Amount[0], payers.Capacity[0], payers.Kind[1], payers.Amount[1], payers.Capacity[1]));
        var table = new RowTable();
        var a = DriveRow(table, DriveA, 1); var b = DriveRow(table, DriveB, 2); var c = DriveRow(table, DriveC, 3);
        provision.Assign(table, payers);
        var aSet = Consumers(table, a); var bSet = Consumers(table, b);
        Assert.Equal([2], aSet.Select(consumer => consumer.Payer));
        Assert.Equal([3, 4], bSet.Select(consumer => consumer.Payer));
        Assert.Equal(1f / 120f / Substeps, payers.Amount[aSet[0].Payer], 1f / 120f / Substeps * Rounding);
        Assert.Equal(.5f / 120f / Substeps, payers.Amount[bSet[0].Payer], .5f / 120f / Substeps * Rounding);
        Assert.Equal(.25f / 120f / Substeps, payers.Amount[bSet[1].Payer], .25f / 120f / Substeps * Rounding);
        Assert.All(aSet.Concat(bSet), consumer => Assert.Equal(payers.Amount[consumer.Payer], consumer.Energy));
        Assert.Equal(0, table.ConsumerCount[c]);
        new BudgetResolver().Resolve(table, payers, Step);
        Assert.Equal((true, true, false), (table.PassMask[a] != RowPasses.None, table.PassMask[b] != RowPasses.None,
            table.PassMask[c] != RowPasses.None));
    }

    // A drive's debits in a tick stay within its tick grant, its share each substep is min(grant/N, G_rem), and the next tick starts
    // afresh (Multi-Domain §1, drive ledger: G_rem = grant less the work debited this tick; failure excluded: a drive spending more than
    // its tick grant, or a tick's debits carried into the next tick's share). A free 1 kg body driven toward 2 m/s by a drive granted
    // 1/120 J at 120 Hz (four substeps) on one source: in each substep its payer holds min(grant/4, grant − debited so far), its debit is
    // within that share, and the tick's debits total at most the grant; after BeginTick and a new grant the share is grant/4 again with
    // nothing debited.
    [Fact]
    public void ADrivesDebitsStayWithinItsTickGrantAndTheNextTickStartsAfresh()
    {
        const float grant = 1f / 120f;
        var provision = new LedgerProvision();
        provision.BeginTick();
        provision.Grant(DriveA, 0, grant);
        var payers = new LedgerPayers();
        var passes = new SubstepPasses();
        var budgets = new BudgetResolver();
        var velocity = Vector3.Zero;
        for (var substep = 0; substep < Substeps; substep++)
        {
            var before = provision.Debited(DriveA, 0);
            provision.Open(payers, [], [], Substeps);
            var table = new RowTable(); var bodies = new RowBodyTable();
            bodies.Add(1, 1f, Quaternion.Identity, Vector3.One, velocity, Vector3.Zero, velocity, Vector3.Zero);
            var r = DriveRow(table, DriveA, 1);
            table.Sort();
            provision.Assign(table, payers);
            var payer = Assert.Single(Consumers(table, r)).Payer;
            Assert.Equal(MathF.Min(grant / Substeps, grant - before), payers.Amount[payer], grant * Rounding);
            budgets.Resolve(table, payers, Step);
            var diagnostics = new SolverDiagnostics();
            diagnostics.BeginTick(); diagnostics.BeginSubstep();
            passes.Push(table, bodies, Step, diagnostics);
            passes.Finish(table, bodies, Step, diagnostics, payers);
            var share = payers.Amount[payer];
            budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
            Assert.True(payers.Debited[payer] > 0f && payers.Debited[payer] <= share * (1f + Rounding),
                $"substep {substep}: debited {payers.Debited[payer]} J of a {share} J share");
            provision.Settle(payers);
            velocity = bodies.Velocity[0];
        }
        Assert.True(provision.Debited(DriveA, 0) <= grant * (1f + Rounding),
            $"tick debits {provision.Debited(DriveA, 0)} J of a {grant} J grant");
        provision.BeginTick();
        provision.Grant(DriveA, 0, grant);
        provision.Open(payers, [], [], Substeps);
        Assert.Equal((0f, grant / Substeps), (provision.Debited(DriveA, 0), payers.Amount[0]));
    }

    // The substep share folds the tick's debits through G_rem, min(grant/N, grant − debited this tick) (Multi-Domain §1, drive ledger;
    // a defined-interface invariant of the provision: failure excluded, a share that ignores what the tick has already debited). A
    // 1 J grant at N = 4 whose first substep's payer records 0.9 J debited: the next substep's share is 0.1 J, not 0.25 J.
    [Fact]
    public void TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN()
    {
        var provision = new LedgerProvision();
        provision.BeginTick();
        provision.Grant(DriveA, 0, 1f);
        var payers = new LedgerPayers();
        provision.Open(payers, [], [], Substeps);
        Assert.Equal(.25f, payers.Amount[0]);
        payers.Debited[0] = .9f;
        provision.Settle(payers);
        provision.Open(payers, [], [], Substeps);
        Assert.Equal(.1f, payers.Amount[0], 1e-6f);
    }
}
