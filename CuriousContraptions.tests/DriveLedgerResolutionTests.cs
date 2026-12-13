using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The drive ledger's L4 resolution and drive request (Multi-Domain §1, drive request and drive ledger; story ENGINE-ROW-KERNEL,
/// the grant-bounded drive and the two-drive split) through the solver kernel and L8 charge test interfaces on built tables: request
/// lanes on the source reservation, λ_cap from the grant, balance, power and effort terms, the reservation order, the store's demand
/// split, holding and unsupplied drives, the capture row's one-sided bound, and L8's charge of a solved substep. The Run cases are
/// <c>DriveLedgerGrantTests</c>, <c>DriveRequestSplitTests</c> and the shipped drives' own tests (<c>MotorTests</c>,
/// <c>DeclaredPrismaticDriveTests</c>).</summary>
public sealed class DriveLedgerResolutionTests
{
    private const float Step = 1f / 480f;
    private const float Epsilon = DriveLedger.DriveResidual;
    /// <summary>Relative f32 rounding of a few products and quotients: no gameplay quantity is this fine; the cases' failures differ
    /// by a factor of 2 or more.</summary>
    private const float Rounding = 1e-5f;

    /// <summary>A budgeted row on body 1's x axis: target <paramref name="target"/>, effort limit <paramref name="effort"/> (N·s). A
    /// drive's grant is its one source lane's grant payer in its consumer set, with the share that payer holds
    /// (<see cref="LedgerProvision.Assign"/>).</summary>
    private static int Budgeted(RowTable table, RowFamily family, ulong source, int index, float target, float effort, BudgetSide side,
        (int Payer, float Share)? grant = null, int store = -1, float demand = 0f, uint body = 1)
    {
        var tableId = family == RowFamily.DeclaredRow ? RowSourceTable.RowSources : RowSourceTable.Drives;
        var r = table.Add(new(family, tableId, source, 0, index, 0), new(tableId, source, 0, index, 0),
            family == RowFamily.DeclaredRow ? RowSoftness.Declared : RowSoftness.Rigid, RowBoundKind.BudgetResolved,
            RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
        table.EffortLimit[r] = effort; table.Side[r] = side; table.StorePayer[r] = store;
        table.Demand[r] = demand;
        if (grant is { } lane) table.AddConsumer(lane.Payer, lane.Share);
        return r;
    }

    // A drive's grant and force are the same at every cadence (Multi-Domain §1: grants are power × dt, G_sub = min(grant/N, G_rem);
    // failure excluded: a drive pushing harder or softer at 60 or 240 Hz, as the fixed 1/120 s phase made it). A drive of effort
    // 100 N·h toward 2 m/s whose lane is granted all of a 1 W source: its cap is P·h/(v_t + ε_v) at 60, 120 and 240 Hz.
    [Theory]
    [InlineData(60, 8)]
    [InlineData(120, 4)]
    [InlineData(240, 2)]
    public void AGrantBoundedDrivesCapIsItsPowerOverItsSpeedAtEveryCadence(int hertz, int substeps)
    {
        const float power = 1f, target = 2f;
        var payers = new LedgerPayers();
        var grant = payers.AddGrant(LedgerPayers.SubstepGrant(power / hertz, substeps, 0f));
        var table = new RowTable();
        var r = Budgeted(table, RowFamily.DriveRow, 1, 0, target, 100f * Step, BudgetSide.TwoSided, (grant, payers.Amount[grant]));
        new BudgetResolver().Resolve(table, payers, Step);
        var expected = power * Step / (target + Epsilon);
        Assert.Equal(expected, table.ImpulseCap[r], expected * Rounding);
        Assert.Equal((-table.ImpulseCap[r], table.ImpulseCap[r]), (table.Lower[r], table.Upper[r]));
        Assert.Equal(table.ImpulseCap[r] * (target + Epsilon), payers.Reserved[grant], expected * target * Rounding);
    }

    // Two drives on one source share it in proportion to their rated power (Multi-Domain §1, drive request; failure excluded: drives
    // split by their targets or loads, so a fast drive starves a slow one). Lanes of 60 N at 2.8 m/s and 20 N at 1.5 m/s request
    // P_rated × dt on a 120 W source at 120 Hz (1 J); short of their 1.65 J sum, the source's one proportional rule grants them in the
    // ratio of their ratings and hands out the whole joule. Control: a 240 W source grants each its whole request.
    [Theory]
    [InlineData(120f, false)]
    [InlineData(240f, true)]
    public void TwoDrivesOnOneSourceShareItByRatedPower(float sourcePower, bool ample)
    {
        const float dt = 1f / 120f;
        float[] requests = [DriveRequest.Request(60f, float.PositiveInfinity, 2.8f, dt), DriveRequest.Request(20f, float.PositiveInfinity, 1.5f, dt)];
        var grants = new float[2];
        ElectricalSupply.Reserve(ElectricalEnable.Enabled, sourcePower * dt, requests, grants);
        if (ample)
        {
            Assert.Equal(requests, grants);
            return;
        }
        Assert.Equal(60f * 2.8001f / (20f * 1.5001f), grants[0] / grants[1], 60f * 2.8001f / (20f * 1.5001f) * Rounding);
        Assert.Equal(sourcePower * dt, grants[0] + grants[1], Rounding);
    }

    // A holding drive (v_t = 0) whose supply delivers keeps its row with bound F_max·h and reserves nothing; one whose supply delivers
    // nothing has no active row (Physics Core §5.5; failure excluded: a supplied brake letting go, or an unsupplied drive holding for free).
    [Theory]
    [InlineData(.01f, true)]
    [InlineData(0f, false)]
    public void AHoldingDriveKeepsItsEffortBoundOnlyWhileItsSupplyDelivers(float share, bool active)
    {
        var payers = new LedgerPayers();
        var grant = payers.AddGrant(share);
        var table = new RowTable();
        var r = Budgeted(table, RowFamily.DriveRow, 1, 0, 0f, 2f * Step, BudgetSide.TwoSided, (grant, payers.Amount[grant]));
        new BudgetResolver().Resolve(table, payers, Step);
        Assert.Equal(active, table.PassMask[r] != RowPasses.None);
        Assert.Equal(active ? 2f * Step : 0f, table.Upper[r]);
        Assert.Equal(0f, payers.Reserved[grant]);
    }

    // Drives sharing a store's balance split it by demand when it cannot cover their wants (Multi-Domain §1, drive ledger; failure
    // excluded: one drive draining a shared store first). Two drives toward 1 m/s, each wanting its effort 10 N·h, demands 2 and 1, on
    // a store of capacity 10 J holding 0.006 J (below their 0.0417 J of wants): their balance shares are 2/3 and 1/3 of it. Control: a
    // store holding 10 J caps each at its effort.
    [Theory]
    [InlineData(.006f, false)]
    [InlineData(10f, true)]
    public void DrivesOnOneStoreSplitItsBalanceByDemand(float balance, bool ample)
    {
        var payers = new LedgerPayers();
        var store = payers.AddStore(balance, 10f);
        var table = new RowTable();
        var a = Budgeted(table, RowFamily.DriveRow, 1, 0, 1f, 10f * Step, BudgetSide.TwoSided, store: store, demand: 2f);
        var b = Budgeted(table, RowFamily.DriveRow, 2, 0, 1f, 10f * Step, BudgetSide.TwoSided, store: store, demand: 1f, body: 2);
        new BudgetResolver().Resolve(table, payers, Step);
        var speed = 1f + Epsilon;
        float expectedA = ample ? 10f * Step : balance * 2f / 3f / speed, expectedB = ample ? 10f * Step : balance / 3f / speed;
        Assert.Equal(expectedA, table.ImpulseCap[a], expectedA * Rounding);
        Assert.Equal(expectedB, table.ImpulseCap[b], expectedB * Rounding);
    }

    // An admitted FiniteWorkActuator release reserves its full shot before any other row (Multi-Domain §1, reservation order; failure
    // excluded: a drive spending the charge a launch was admitted on). A release toward 6 m/s and a drive toward 1 m/s on one 4 J store:
    // the release's cap is 4 J/(6 m/s + ε_v) and the drive, finding no payable balance left, has no active row. Control: without the
    // release the drive is active.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives(bool release)
    {
        var payers = new LedgerPayers();
        var store = payers.AddStore(4f, 4f);
        var table = new RowTable();
        var drive = Budgeted(table, RowFamily.DriveRow, 1, 0, 1f, 10f * Step, BudgetSide.TwoSided, store: store, demand: 1f, body: 2);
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
        Assert.Equal(!release, table.PassMask[drive] != RowPasses.None);
        if (!release) return;
        var shot = Enumerable.Range(0, table.Count).Single(r => table.Key[r].Family == RowFamily.FiniteWorkActuatorRelease);
        Assert.Equal(4f / (6f + Epsilon), table.ImpulseCap[shot], Rounding);
        Assert.Equal((0f, table.ImpulseCap[shot]), (table.Lower[shot], table.Upper[shot]));
    }

    // The rotary capture's row is bounded on its target's side only, at λ_cap = min(b·|Ω|·h, E_c/(|Ω| + ε_v)) (Multi-Domain §4, one
    // mechanism; failure excluded: a capture turning its rotor with more work than its sources' allocations carry, or a capture that
    // cannot resist a rotor driven faster than Ω). b = 0.2 N·m·s, Ω = ±4 rad/s, two driving sources whose allocations carry 3 : 1 of
    // E_c. With E_c = 10⁻⁴ J the energy term binds; with 1 J the standstill term 0.2·4·h does. The other side is open, and the reserved
    // share λ_cap·(|Ω| + ε_v) is reserved from the two sources' payers 3 : 1.
    [Theory]
    [InlineData(4f, 1e-4f)]
    [InlineData(4f, 1f)]
    [InlineData(-4f, 1e-4f)]
    public void ACaptureRowIsBoundedOnItsTargetsSideByItsStandstillAndAllocationTerms(float target, float energy)
    {
        var payers = new LedgerPayers();
        var first = payers.AddGrant(10f); var second = payers.AddGrant(10f);
        var table = new RowTable();
        var r = Budgeted(table, RowFamily.DeclaredRow, 3, 0, target, .2f * MathF.Abs(target) * Step, BudgetSide.TargetSide);
        table.AddConsumer(first, .75f * energy);
        table.AddConsumer(second, .25f * energy);
        new BudgetResolver().Resolve(table, payers, Step);
        var expected = MathF.Min(.2f * 4f * Step, energy / (4f + Epsilon));
        Assert.Equal(expected, table.ImpulseCap[r], expected * Rounding);
        Assert.Equal(target > 0f ? (float.NegativeInfinity, expected) : (-expected, float.PositiveInfinity), (table.Lower[r], table.Upper[r]),
            new ToleranceComparer(expected * Rounding));
        Assert.Equal(3f, payers.Reserved[first] / payers.Reserved[second], 3f * Rounding);
    }

    // L8 charges the solved substep's actual work and the grant pays it (Multi-Domain §1; failure excluded: a drive's work charged at
    // its target instead of its motion, or a drive doing more work in a substep than its grant share allows). A free 1 kg body at rest
    // driven toward 2 m/s by a 1 W lane at 120 Hz: Relax spends the cap, the body leaves at λ_cap/m, the charge is λ·J·v_after, within
    // the reserved share, all debited from the grant with no shortfall.
    [Fact]
    public void ASolvedSubstepsDriveIsChargedItsWorkWithinItsGrantShare()
    {
        var payers = new LedgerPayers();
        var grant = payers.AddGrant(LedgerPayers.SubstepGrant(1f / 120f, 4, 0f));
        var share = payers.Amount[grant];
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var r = Budgeted(table, RowFamily.DriveRow, 1, 0, 2f, 100f * Step, BudgetSide.TwoSided, (grant, payers.Amount[grant]));
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        var cap = table.ImpulseCap[r];
        Assert.Equal(cap, passes.Impulse[r], cap * Rounding);
        Assert.Equal(cap, bodies.Velocity[0].X, cap * Rounding);
        var charge = passes.Impulse[r] * bodies.Velocity[0].X;
        Assert.True(charge <= share, $"charge {charge} J against a {share} J share");
        Assert.Equal(charge, payers.Debited[grant], charge * Rounding);
        Assert.Empty(diagnostics.Shortfalls.ToArray());
    }

    // The capture's payment (Multi-Domain §4, one mechanism: its positive charge, the work it did turning the rotor up, is debited to
    // its driving sources' payers in proportion to their allocations' energies; a negative charge refills nothing; failure excluded: a
    // capture's work paid by the wrong source, or a braking capture refilling one). A free rotor of 0.1 kg·m² under
    // Declared(0, 0.2 N·m·s, 4 rad/s), its sources' allocations 0.75 J and 0.25 J: from rest the row turns the rotor up and is charged
    // λ·ω_after, debited 3 : 1 within its reserved share, with no shortfall. Control: the rotor spinning at 8 rad/s, above Ω, is
    // braked (negative charge) and debited nothing.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(8f, false)]
    public void ACapturesPositiveWorkIsDebitedToItsSourcesByTheirAllocations(float spin, bool paid)
    {
        var payers = new LedgerPayers();
        var first = payers.AddGrant(10f); var second = payers.AddGrant(10f);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, new(10f), Vector3.Zero, new(0f, 0f, spin), Vector3.Zero, new(0f, 0f, spin));
        var r = table.Add(new(RowFamily.DeclaredRow, RowSourceTable.RowSources, 3, 0, 0, 0), new(RowSourceTable.RowSources, 3, 0, 0, 0),
            RowSoftness.Declared, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax);
        table.AddEntry(1, Vector3.Zero, Vector3.UnitZ);
        table.Damping[r] = .2f; table.TargetPush[r] = table.TargetRelax[r] = 4f;
        table.EffortLimit[r] = .2f * 4f * Step; table.Side[r] = BudgetSide.TargetSide;
        table.AddConsumer(first, .75f);
        table.AddConsumer(second, .25f);
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        var charge = passes.Impulse[r] * bodies.Spin[0].Z;
        Assert.Empty(diagnostics.Shortfalls.ToArray());
        if (!paid)
        {
            Assert.True(charge < 0f, $"braking charge {charge}");
            Assert.Equal((0f, 0f), (payers.Debited[first], payers.Debited[second]));
            return;
        }
        Assert.True(charge > 0f && charge <= table.ImpulseCap[r] * (4f + Epsilon), $"charge {charge}");
        Assert.Equal(charge, payers.Debited[first] + payers.Debited[second], charge * Rounding);
        Assert.Equal(3f, payers.Debited[first] / payers.Debited[second], 3f * Rounding);
    }

    private sealed class ToleranceComparer(float tolerance) : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) x, (float, float) y) => Close(x.Item1, y.Item1) && Close(x.Item2, y.Item2);
        public int GetHashCode((float, float) obj) => 0;
        private bool Close(float a, float b) => a == b || MathF.Abs(a - b) <= tolerance;
    }
}
