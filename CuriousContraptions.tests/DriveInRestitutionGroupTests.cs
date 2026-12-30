using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>A budgeted drive and a release's kick inside one restitution group (Physics Core §5.6 items 4 and 5, pass work; Solver Annex
/// box rows; story ENGINE-ROW-KERNEL, the drive and kick in one group) through the solver kernel and L8 charge test interfaces on a
/// built table: the strike substep of a sphere on the top face of a head held rising at 0.5 m/s by a vertical drive fed by a 120 W lane
/// at 120 Hz, as L4 writes it (one contact normal row between them, the drive row on the head's axis and the release's kick row along
/// the contact). Zero gravity within the substep. The restitution cap admitting a drive's work in its group is observed on a Run by
/// <see cref="RestitutionPassTests.ADrivenPaddleBouncesTheSphereItStrikesAtOnePlusETimesItsSpeed"/>.</summary>
public sealed class DriveInRestitutionGroupTests
{
    private const float Step = 1f / 480f;
    private const float Head = .5f;

    // A drive and a kick in one group (story ENGINE-ROW-KERNEL, the drive and the kick row in one group; failure excluded: a drive pushing
    // harder than its declared force through a bounce or a kick, or a launch from a moving launcher faster or slower than its target).
    // A 1 kg sphere landing at √(2g × 0.5 m) = 3.13 m/s on a release (target 4 m/s, 20 J store) on a 2 kg head, pair e = 0.5 and
    // threshold 0.5 m/s, its drive capped at 40 N (0.083 N·s per substep), so the impact holds it at its cap. The drive's grant is the
    // lane's 120 W over one 1/480 s substep, 0.25 J (1 J per 120 Hz tick over its four substeps). Asserted: the drive's committed
    // impulse over Relax, PostBounce and Kick within F_max·h (within 1 %; failure excluded: a box row given its whole bound again in each
    // pass after Relax, up to three times F_max·h, 0.25 N·s against 0.083 N·s), the sphere leaving at 4 m/s relative to the head's
    // committed velocity (1 %), and the store falling by the release's work, its committed impulse times the mean of the speed it starts
    // from, the bounce of half the 3.63 m/s approach, and the 4 m/s it reaches (2 %; failure: λ·v_t, 38 % more).
    //
    // Coordinator exception (coordinator ruling under owner delegation, 19 December 2026): kept on a built table because no Run reaches
    // a release on a driven body. A release's owner must be static ("Contact work requires a static owner, exact reservoir and a
    // dynamic target.", PhysicsDeclarations.cs:442; PhysicsGpuAbi.ContactWork.cs:68), so no release rides a driven head
    // (deferred-work.md#kernel-branch-reachability). Its setup therefore runs the solver kernel's passes and L8's charge on the built
    // table, and each asserted outcome is a different clause of the acceptance row (epics :4629) read from the
    // stage that produces it: the drive's impulse and the launch from Resolve, Push and Finish, the store's fall from Charge, so no stage
    // can be dropped without dropping a clause.
    //
    // Run in forward and reverse insertion order (epics :4651): the sphere and the head are two dynamic bodies coupled by the contact,
    // in one group with a drive and a release. Forward, the rows are added normal, drive, release; reversed, release, drive, normal (the
    // release then names the normal row by the index it will be added at). Predicted: the same readings in both orders (failure
    // excluded: a drive or kick whose result depends on the order its rows were written in).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADriveAndAKickInOneGroupKeepTheDrivesCapAndTheLaunchsTarget(bool reversed)
    {
        const float sphereSpeed = 3.13f, force = 40f, kick = 4f, grant = .25f;
        var table = new RowTable(); var bodies = new RowBodyTable(); var payers = new LedgerPayers();
        var lane = payers.AddGrant(grant);
        var store = payers.AddStore(20f, 20f);
        bodies.Add(1, 1f, Quaternion.Identity, new(250f), new(0f, -sphereSpeed, 0f), Vector3.Zero, new(0f, -sphereSpeed, 0f), Vector3.Zero);
        bodies.Add(2, .5f, Quaternion.Identity, new(10f), new(0f, Head, 0f), Vector3.Zero, new(0f, Head, 0f), Vector3.Zero);
        const ulong pair = 1UL << 32 | 2;
        var normalAt = reversed ? 2 : 0;
        int drive = -1, release = -1;
        LawScene.InOrder(reversed,
            () =>
            {
                var normal = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, pair, 0, 0),
                    new(RowSourceTable.ContactPairs, 0, pair, 0, 0), RowSoftness.Soft, RowBoundKind.Fixed,
                    RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
                if (normal != normalAt) throw new InvalidOperationException($"fixture: the normal row was added at {normal}, not {normalAt}");
                table.AddEntry(1, Vector3.UnitY, Vector3.Zero);
                table.AddEntry(2, -Vector3.UnitY, Vector3.Zero);
                // The open gap's speculative slop, s_slop = 0.2 mm (docs/design/physics-core-and-soa.md:184, Physics Core §5.5 Speculative).
                table.Error[normal] = -.0002f; table.Lower[normal] = 0f;
                table.Restitution[normal] = .5f; table.BounceThreshold[normal] = .5f; table.Approach[normal] = sphereSpeed + Head;
            },
            () =>
            {
                drive = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, 2, 0, 0, 0), new(RowSourceTable.Drives, 2, 0, 0, 0),
                    RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
                table.AddEntry(2, Vector3.UnitY, Vector3.Zero);
                table.TargetPush[drive] = table.TargetRelax[drive] = table.TargetPostBounce[drive] = table.TargetKick[drive] = Head;
                table.EffortLimit[drive] = force * Step; table.AddConsumer(drive, lane, payers.Amount[lane]);
            },
            () =>
            {
                release = table.Add(new(RowFamily.ContactWorkRelease, RowSourceTable.ContactWorks, 1, pair, 0, 0),
                    new(RowSourceTable.ContactWorks, 1, pair, 0, 0), RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Kick);
                table.AddEntry(1, Vector3.UnitY, Vector3.Zero);
                table.AddEntry(2, -Vector3.UnitY, Vector3.Zero);
                table.TargetKick[release] = kick; table.Side[release] = BudgetSide.Release; table.StorePayer[release] = store;
                table.AddNormalRow(normalAt, 0f);
            });
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, passes.ReleaseWorks, payers, diagnostics);
        var cap = force * Step;
        Assert.True(MathF.Abs(passes.Impulse[drive]) <= cap * 1.01f, $"drive impulse {passes.Impulse[drive]} against its cap {cap}");
        Assert.Equal(kick, bodies.Velocity[0].Y - bodies.Velocity[1].Y, kick * .01f);
        const float bounce = .5f * (sphereSpeed + Head);
        var charge = passes.Impulse[release] * .5f * (bounce + kick);
        Assert.Equal(charge, 20f - payers.Amount[store], charge * .02f);
    }
}
