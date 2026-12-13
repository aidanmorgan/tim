using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>A budgeted drive inside a restitution group (Physics Core §5.6 items 4 and 5, pass work; Solver Annex box rows; story
/// ENGINE-ROW-KERNEL, the restitution cap with drive work and the drive and kick in one group) through the solver kernel and L8 charge
/// test interfaces on built tables: the strike substep of a sphere on the top face of a head held rising at 0.5 m/s by a vertical
/// drive fed by a 120 W lane at 120 Hz, as L4 writes it (one contact normal row between them, the drive row on the head's axis and,
/// for the launch, the release's kick row along the contact). Zero gravity within the substep. Each case runs with its rows inserted in
/// forward and in reverse order (epics :4651). The Run cases of a release kicking inside a restitution group are
/// <see cref="ContactWorkKickTests"/>' Run cases (<see cref="ContactWorkKickTests.AReleaseOnARunChargesItsLaunchAndTheBallRisesToTheTarget"/>
/// and those after it).</summary>
public sealed class DriveInRestitutionGroupTests
{
    private const float Step = 1f / 480f;
    private const float Head = .5f;

    private sealed record Strike(RowBodyTable Bodies, LedgerPayers Payers, SubstepPasses Passes, int Drive, int Release, int Store);

    /// <summary>The strike: sphere (body 1) closing on the head (body 2) at <paramref name="sphereSpeed"/> downward, the head rising at
    /// 0.5 m/s, pair e = 0.5 and threshold 0.5 m/s; the drive's force cap <paramref name="force"/> N; a release of target
    /// <paramref name="kick"/> m/s on a 20 J store when <paramref name="kick"/> is positive. The rows are inserted normal, drive,
    /// release, or release, drive, normal when <paramref name="reversed"/> (the release then names the normal row by the index it is
    /// added at).</summary>
    private static Strike Solve(float sphereMass, float sphereSpeed, float force, float kick, bool reversed)
    {
        var table = new RowTable(); var bodies = new RowBodyTable(); var payers = new LedgerPayers();
        var grant = payers.AddGrant(LedgerPayers.SubstepGrant(120f / 120f, 4, 0f));
        var store = payers.AddStore(20f, 20f);
        bodies.Add(1, 1f / sphereMass, Quaternion.Identity, new(2.5f / (sphereMass * .01f)), new(0f, -sphereSpeed, 0f), Vector3.Zero,
            new(0f, -sphereSpeed, 0f), Vector3.Zero);
        bodies.Add(2, .5f, Quaternion.Identity, new(10f), new(0f, Head, 0f), Vector3.Zero, new(0f, Head, 0f), Vector3.Zero);
        const ulong pair = 1UL << 32 | 2;
        var rows = kick > 0f ? 3 : 2;
        var normalAt = reversed ? rows - 1 : 0;
        int drive, release = -1;
        void Normal()
        {
            var normal = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, pair, 0, 0),
                new(RowSourceTable.ContactPairs, 0, pair, 0, 0), RowSoftness.Soft, RowBoundKind.Fixed,
                RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            Assert.Equal(normalAt, normal);
            table.AddEntry(1, Vector3.UnitY, Vector3.Zero);
            table.AddEntry(2, -Vector3.UnitY, Vector3.Zero);
            table.Error[normal] = -ContactRowAssembly.SpeculativeSlop; table.Lower[normal] = 0f;
            table.Restitution[normal] = .5f; table.BounceThreshold[normal] = .5f; table.Approach[normal] = sphereSpeed + Head;
        }
        void Drive()
        {
            drive = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, 2, 0, 0, 0), new(RowSourceTable.Drives, 2, 0, 0, 0),
                RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            table.AddEntry(2, Vector3.UnitY, Vector3.Zero);
            table.TargetPush[drive] = table.TargetRelax[drive] = table.TargetPostBounce[drive] = table.TargetKick[drive] = Head;
            table.EffortLimit[drive] = force * Step; table.AddConsumer(drive, grant, payers.Amount[grant]);
        }
        void Release()
        {
            if (kick <= 0f) return;
            release = table.Add(new(RowFamily.ContactWorkRelease, RowSourceTable.ContactWorks, 1, pair, 0, 0),
                new(RowSourceTable.ContactWorks, 1, pair, 0, 0), RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Kick);
            table.AddEntry(1, Vector3.UnitY, Vector3.Zero);
            table.AddEntry(2, -Vector3.UnitY, Vector3.Zero);
            table.TargetKick[release] = kick; table.Side[release] = BudgetSide.Release; table.StorePayer[release] = store;
            table.AddNormalRow(normalAt, 0f);
        }
        if (reversed) { Release(); Drive(); Normal(); }
        else { Normal(); Drive(); Release(); }
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        return new(bodies, payers, passes, drive, release, store);
    }

    // The restitution cap admits the work the group's budgeted rows did (Physics Core §5.6 item 4, pass work; failure excluded: a bounce
    // off a moving driven part visibly weak). A 0.1 kg sphere moving down at 1 m/s strikes a 2 kg head held at 0.5 m/s by a 200 N drive
    // (cap 0.42 N·s per substep, above the 0.225 N·s the strike needs): the sphere leaves at 0.5 + 0.5 × 1.5 = 1.25 m/s (1 %) and the
    // head keeps 0.5 m/s (1 %). The cap is max(0.263, 0.300 + 0.075) + 0.0375 J, the drive's Relax and PostBounce work; a cap that
    // omitted that work, 0.300 J, would scale the sphere to 1.0 m/s.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRestitutionCapAdmitsTheWorkADriveDidInTheGroup(bool reversed)
    {
        var strike = Solve(.1f, 1f, 200f, 0f, reversed);
        Assert.Equal(1.25f, strike.Bodies.Velocity[0].Y, 1.25f * .01f);
        Assert.Equal(Head, strike.Bodies.Velocity[1].Y, Head * .01f);
        Assert.Equal(.225f, strike.Passes.Impulse[strike.Drive], .225f * .01f);
    }

    // A drive and a kick in one group (story ENGINE-ROW-KERNEL, the drive and the kick row in one group; failure excluded: a drive pushing
    // harder than its declared force through a bounce or a kick, or a launch from a moving launcher faster or slower than its target).
    // A 1 kg sphere landing at 3.13 m/s on a release (target 4 m/s, 20 J store) on the head, its drive capped at 40 N (0.083 N·s per
    // substep), so the impact holds it at its cap: its committed impulse over Relax, PostBounce and Kick stays within F_max·h (within f32
    // rounding of the bound), the sphere leaves at 4 m/s relative to the head's committed velocity (1 %), and the store falls by λ·v_t
    // of the release's committed impulse (2 %).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADriveAndAKickInOneGroupKeepTheDrivesCapAndTheLaunchsTarget(bool reversed)
    {
        var strike = Solve(1f, MathF.Sqrt(2f * 9.81f * .5f), 40f, 4f, reversed);
        var cap = 40f * Step;
        var drive = strike.Passes.Impulse[strike.Drive];
        Assert.True(MathF.Abs(drive) <= cap * (1f + 1e-6f), $"drive impulse {drive} against its cap {cap}");
        Assert.Equal(4f, strike.Bodies.Velocity[0].Y - strike.Bodies.Velocity[1].Y, 4f * .01f);
        var charge = strike.Passes.Impulse[strike.Release] * 4f;
        Assert.Equal(charge, 20f - strike.Payers.Amount[strike.Store], charge * .02f);
    }
}
