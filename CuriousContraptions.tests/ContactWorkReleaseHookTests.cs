using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>L4's <c>ContactWork</c> release rows (Multi-Domain §1, contact work; Physics Core §5.6 item 1) through
/// <see cref="RowAssembler"/>'s hook on L1's <c>ContactWork</c> table and the solver kernel test interface on a built contact: the
/// release row follows its contact's normal row, carries the release's target and store and lists the normal rows between its owner
/// and its target, is named among its patch's normal rows so the Kick pass's friction bound counts its λ, and a <c>TargetSpeed</c>
/// below the 2⁻⁶ m/s floor adds no row. The reader over the delivered <c>ContactWork</c> table is the cutover's.</summary>
public sealed class ContactWorkReleaseHookTests
{
    private const float Step = 1f / 480f;
    private const float Friction = .5f;

    /// <summary>One work (slot 7) that releases on every target once, as L1's table releases each work at most once per target.</summary>
    private sealed class Releases(float targetSpeed, int store) : IContactWorkReleases
    {
        private readonly HashSet<SimBody> _released = [];

        public bool TryRelease(ContactPoint point, float approach, out ContactWorkRelease release)
        {
            release = new(7, store, targetSpeed);
            return targetSpeed > 0f && _released.Add(point.A.Motion == RigidMotionKind.Dynamic ? point.A : point.B);
        }
    }

    /// <summary>A free 1 kg body (slot 1) resting 0.1 mm into a static floor (slot 0), its contact point at its centre of mass so the
    /// contact turns nothing, sliding at 3 m/s along x and closing at 0.5 m/s; friction 0.5, restitution 0.</summary>
    private static (RowSources Sources, SimBody Body) Contact(IContactWorkReleases? releases)
    {
        var floor = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = Vector3.One, Vx = 3, Vy = -.5f, BodySlot = 1 };
        WorkshopCollisionKernels.UpdateDynamicFrame(body);
        var point = new ContactPoint { A = body, B = floor, ColA = new() { Index = 0, Friction = Friction, Body = body },
            ColB = new() { Index = 1, Friction = Friction, Body = floor }, Ny = 1, Gap = -.0001f,
            Px = body.CentreOfMass.X, Py = body.CentreOfMass.Y, Pz = body.CentreOfMass.Z };
        return (new() { BodySlots = 2, DynamicBodies = [body], Contacts = [point], ContactWorks = releases }, body);
    }

    private static int Only(RowTable table, RowFamily family)
    {
        var rows = Enumerable.Range(0, table.Count).Where(r => table.Key[r].Family == family).ToArray();
        return Assert.Single(rows);
    }

    // A release on a contact adds one row right after its normal row, on the same normal, with the release's target and store, listing
    // the contact's normal row, and the friction rows name it with the normal row (failure excluded: a release row missing from its
    // patch's normal rows, so the Kick pass's friction ignores the kick's λ, or a release row on another contact or store). Reader
    // releasing at 3 m/s on store 0.
    [Fact]
    public void AReleaseRowFollowsItsNormalRowAndJoinsItsPatchsNormalRows()
    {
        var table = new RowTable();
        new RowAssembler().Assemble(table, new RowBodyTable(), Contact(new Releases(3f, 0)).Sources, Step);
        var normal = Only(table, RowFamily.ContactNormal);
        var release = Only(table, RowFamily.ContactWorkRelease);
        Assert.Equal(normal + 1, release);
        Assert.Equal((BudgetSide.Release, 0, 3f, RowPasses.Kick, RowBoundKind.BudgetResolved),
            (table.Side[release], table.StorePayer[release], table.TargetKick[release], table.PassMask[release], table.Bound[release]));
        Assert.Equal([normal], table.NormalRows.AsSpan(table.NormalStart[release], table.NormalCount[release]).ToArray());
        Assert.Equal((RowSourceTable.ContactWorks, 7UL), (table.Key[release].Table, table.Key[release].Source));
        Assert.Equal(table.EntryTranslation[table.EntryStart[normal]], table.EntryTranslation[table.EntryStart[release]]);
        var friction = Enumerable.Range(0, table.Count).Where(r => table.Key[r].Family == RowFamily.FrictionPatch).ToArray();
        Assert.Equal(2, friction.Length);
        Assert.All(friction, r => Assert.Equal([normal, release],
            table.NormalRows.AsSpan(table.NormalStart[r], table.NormalCount[r]).ToArray()));
    }

    // No release, or a TargetSpeed below the 2⁻⁶ m/s floor, adds no row; the floor itself does (failure excluded: a release acting
    // as off still kicking, or a release at the floor dropped). Reader declining; releasing at 2⁻⁷ m/s; at 2⁻⁶ m/s.
    [Theory]
    [InlineData(0f, false)]
    [InlineData(1f / 128f, false)]
    [InlineData(1f / 64f, true)]
    public void ATargetSpeedBelowTheFloorAddsNoReleaseRow(float target, bool row)
    {
        var table = new RowTable();
        new RowAssembler().Assemble(table, new RowBodyTable(), Contact(new Releases(target, 0)).Sources, Step);
        Assert.Equal(row, Enumerable.Range(0, table.Count).Any(r => table.Key[r].Family == RowFamily.ContactWorkRelease));
        Assert.All(Enumerable.Range(0, table.Count).Where(r => table.Key[r].Family == RowFamily.FrictionPatch),
            r => Assert.Equal(row ? 2 : 1, table.NormalCount[r]));
    }

    // The Kick pass's friction bound counts the kick's λ as its contact's normal impulse (§5.6 item 1; failure excluded: a kicked
    // body sliding on as if only its resting contact pressed it). The 1 kg body sliding at 3 m/s and closing at 0.5 m/s, kicked to
    // 3 m/s off the floor from a 20 J store: Relax's soft normal row takes N ≤ 0.5 N·s and friction at most 0.25 N·s, leaving at least
    // 2.75 m/s; the kick brings the normal speed to 3 m/s, so the contact's normal impulses total 3.5 N·s and its friction 0.5 × 3.5 =
    // 1.75 N·s: the body leaves at 3 m/s up and 1.25 m/s along x. Without the release (control) it keeps sliding at 2.75 m/s or more,
    // without rising.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKickPassFrictionCountsTheKicksImpulse(bool kicked)
    {
        var (sources, _) = Contact(kicked ? new Releases(3f, 0) : null);
        var table = new RowTable(); var bodies = new RowBodyTable();
        new RowAssembler().Assemble(table, bodies, sources, Step);
        var payers = new LedgerPayers();
        payers.AddStore(20f, 20f);
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        // Within 1 % of the 3 m/s scale: kicked and control differ by 1.5 m/s along x and 3 m/s up.
        if (kicked)
        {
            Assert.Equal(1.25f, bodies.Velocity[0].X, .03f);
            Assert.Equal(3f, bodies.Velocity[0].Y, .03f);
            return;
        }
        Assert.InRange(bodies.Velocity[0].X, 2.75f - .03f, 3f);
        Assert.True(bodies.Velocity[0].Y <= 0f, $"the unkicked body rose at {bodies.Velocity[0].Y} m/s");
    }

    /// <summary>The body of <see cref="Contact"/> on two colliders of the same static floor (Multi-Domain §1, contact work: a release
    /// belongs to its owner body): the floor's collider 1, first in the canonical pair order, 5 mm below the body, a speculative contact
    /// that a 0.5 m/s approach does not close in a substep (1.04 mm of travel); and its collider 2 with the body 0.1 mm into it
    /// (<paramref name="secondTouches"/>) or also 5 mm below it. Both points at the body's centre of mass, along +y. L3's points are
    /// given in <paramref name="reversed"/> order.</summary>
    private static RowSources TwoColliders(IContactWorkReleases releases, bool secondTouches, bool reversed)
    {
        var floor = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = Vector3.One, Vx = 3, Vy = -.5f, BodySlot = 1 };
        WorkshopCollisionKernels.UpdateDynamicFrame(body);
        var own = new SimCollider { Index = 0, Friction = Friction, Body = body };
        ContactPoint Point(int collider, float gap) => new()
        {
            A = body, B = floor, ColA = own, ColB = new() { Index = collider, Friction = Friction, Body = floor }, Ny = 1, Gap = gap,
            Px = body.CentreOfMass.X, Py = body.CentreOfMass.Y, Pz = body.CentreOfMass.Z
        };
        var first = Point(1, .005f);
        var second = Point(2, secondTouches ? -.0001f : .005f);
        return new() { BodySlots = 2, DynamicBodies = [body], Contacts = reversed ? [second, first] : [first, second], ContactWorks = releases };
    }

    // A release belongs to its owner body, so it fires when any normal row between the owner and the target is loaded, and its kick is
    // split over the loaded rows only (Multi-Domain §1, contact work; Physics Core §5.6 item 1). L1's table releases on the first point
    // in the canonical pair order, the floor's speculative collider 1, which never closes; the body lands on collider 2. The release
    // lists both normal rows, gives the unloaded one a share of 0 and the loaded one 1, and each patch's Kick-pass friction counts only
    // its own share: the body leaves as the single-contact kick above does, 3 m/s up and 1.25 m/s along x (within 1 % of the 3 m/s
    // scale; failure excluded: a launcher whose kick is swallowed because a flush collider of the same part was offered it first, or a
    // kick counted as grip on a patch that carried none of it). Control: neither row loaded (both 5 mm below), the release expires, no
    // Kick call, and the body keeps closing. Both L3 orders give the same rows.
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void AReleaseFiresOnTheOwnersLoadedColliderAndSplitsItsKickOverTheLoadedRowsOnly(bool secondTouches, bool reversed)
    {
        var table = new RowTable(); var bodies = new RowBodyTable();
        var assembler = new RowAssembler();
        assembler.Assemble(table, bodies, TwoColliders(new Releases(3f, 0), secondTouches, reversed), Step);
        var release = Only(table, RowFamily.ContactWorkRelease);
        var normals = assembler.ContactNormalRows.ToArray();
        Assert.Equal(normals, table.NormalRows.AsSpan(table.NormalStart[release], table.NormalCount[release]).ToArray());
        Assert.Equal(new ContactReleaseRow(release, 7, 0), Assert.Single(assembler.ContactReleases));
        var payers = new LedgerPayers();
        payers.AddStore(20f, 20f);
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        if (!secondTouches)
        {
            Assert.Equal(0, diagnostics.Calls(0, SolverPass.Kick));
            Assert.True(bodies.Velocity[0].Y < 0f, $"the unloaded release kicked the body to {bodies.Velocity[0].Y} m/s");
            return;
        }
        Assert.Equal((0f, 1f), (table.NormalShareOf(release, normals[0]), table.NormalShareOf(release, normals[1])));
        var friction = Enumerable.Range(0, table.Count).Where(r => table.Key[r].Family == RowFamily.FrictionPatch).ToArray();
        Assert.Equal([0f, 0f, 1f, 1f], friction.Select(r => table.NormalShareOf(r, release)).Order().ToArray());
        Assert.Equal(1.25f, bodies.Velocity[0].X, .03f);
        Assert.Equal(3f, bodies.Velocity[0].Y, .03f);
    }
}
