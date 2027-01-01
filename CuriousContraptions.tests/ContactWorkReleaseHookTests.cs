using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>A <c>ContactWork</c> release's Kick pass friction on an owner with two loaded frictional colliders (Multi-Domain §1,
/// contact work; Physics Core §5.6 item 1), through <see cref="RowAssembler"/>'s hook on L1's <c>ContactWork</c> table and the solver
/// kernel test interface on built contacts. The release row's other behaviour is observed on Runs: its friction share on one frictional contact (<c>RestitutionPassTests.AKickGripsByItsOwnImpulse…</c>), its target
/// and store (<c>ContactWorkKickTests</c>), its firing on the owner's loaded collider and not its unloaded one
/// (<c>ContactWorkKickTests.AReleaseFiresWhenTheOwnersSecondColliderCarriesTheLanding</c>), and a <c>TargetSpeed</c> below the
/// 2⁻⁶ m/s floor adding no kick (<c>ReleaseAdmissionTests.AContactWorkTargetBelowTheFloorAddsNoRow</c>).</summary>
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

    /// <summary>A free 1 kg body (slot 1) sliding at 3 m/s along x and closing at 0.5 m/s on two colliders of the same static floor (slot
    /// 0; Multi-Domain §1, contact work: a release belongs to its owner body): the floor's collider 1, first in the canonical pair order,
    /// 5 mm below the body, a speculative contact that a 0.5 m/s approach does not close in a substep (1.04 mm of travel); and its
    /// collider 2 with the body 0.1 mm into it. Both points at the body's centre of mass, along +y, so the contacts turn nothing;
    /// friction 0.5, restitution 0.</summary>
    private static RowSources TwoColliders(IContactWorkReleases releases) => Sliding(releases, (1, .005f), (2, -.0001f));

    /// <summary>The same body over the given colliders of the floor, each at its gap in metres.</summary>
    private static RowSources Sliding(IContactWorkReleases releases, params (int Collider, float Gap)[] under)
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
        return new() { BodySlots = 2, DynamicBodies = [body], Contacts = [.. under.Select(at => Point(at.Collider, at.Gap))], ContactWorks = releases };
    }

    // A contact that rubbed in one substep is 5 mm open in the next, and the body comes back at 0.5 m/s (1.04 mm in a substep), so it
    // touches nothing. Outcome: in Push the body slides on at its 3 m/s, whether or not a release fires over the gap. The memory of the
    // friction is 0.5 × 0.5 N·s on 1 kg. Failure excluded: a release's row, which knows no gap, counts as a contact that touches; the
    // body is then held back in the air to 2.75 m/s (half that gap is allowed). Built by hand, because no Run fires a release over the
    // gap of a contact that rubbed one substep before on demand.
    [Theory]
    [InlineData(0f)]
    [InlineData(3f)]
    public void AContactThatHasOpenedDoesNotRubAlsoWhenAReleaseFiresOverItsGap(float releaseSpeed)
    {
        var table = new RowTable(); var bodies = new RowBodyTable(); var assembler = new RowAssembler(); var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        assembler.Assemble(table, bodies, Sliding(new Releases(0f, 0), (1, -.0001f)), Step);
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        Assert.InRange(bodies.Velocity[0].X, 2.6f, 2.9f);
        diagnostics.BeginSubstep();
        assembler.Assemble(table, bodies, Sliding(new Releases(releaseSpeed, 0), (1, .005f)), Step);
        passes.Push(table, bodies, Step, diagnostics);
        Assert.Equal(3f, passes.PushVelocity[0].X, .125f);
    }

    // A release fires when any normal row between the owner and the target is loaded, and its kick is split over the loaded rows only,
    // each patch's Kick-pass friction counting only its own share (Multi-Domain §1, contact work; Physics Core §5.6 item 1). L1's table
    // releases on the first point in the canonical pair order, the floor's speculative collider 1, which never closes; the body lands on
    // collider 2. Kicked to 3 m/s off the floor from a 20 J store: Relax's soft normal row takes N ≤ 0.5 N·s and friction at most
    // 0.25 N·s; the kick brings the normal speed to 3 m/s, so the loaded contact's normal impulses total 3.5 N·s and its friction
    // 0.5 × 3.5 = 1.75 N·s: the body leaves at 3 m/s up and 3 − 1.75 = 1.25 m/s along x (within 0.03 m/s, half the smaller defect gap).
    // Failures excluded: a launcher whose kick is swallowed because a flush collider of the same part was offered it first (the body
    // still closing, against 3 m/s up); the kick's grip counted on the unloaded patch, whose collider-1 friction then adds a second
    // 1.5 N·s, its bound reached by the 3 m/s slide (the body stopped along x, 0 against 1.25 m/s); or the kick's grip on no patch, the
    // body sliding on at 2.75 m/s or more.
    [Fact]
    public void AReleaseFiresOnTheOwnersLoadedColliderAndSplitsItsKickOverTheLoadedRowsOnly()
    {
        var table = new RowTable(); var bodies = new RowBodyTable();
        new RowAssembler().Assemble(table, bodies, TwoColliders(new Releases(3f, 0)), Step);
        var payers = new LedgerPayers();
        payers.AddStore(20f, 20f);
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        Assert.Equal(1.25f, bodies.Velocity[0].X, .03f);
        Assert.Equal(3f, bodies.Velocity[0].Y, .03f);
    }
}
