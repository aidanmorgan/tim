using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The row path's producers of what only the replaced solvers write today (story ENGINE-ROW-KERNEL; Physics Core §4 step 8):
/// each contact point's committed normal impulse and approach (<see cref="ContactObservations.CommitPoints"/>), which triggers,
/// <c>ContactWork</c> events, contact-load sensors and integrity samples read; each dynamic body's work-window contact impulses
/// (<see cref="ContactObservations.AccumulateWindows"/>), which retention and transmission work read; and, on a captured row run, the
/// substep-start pose and the tick's rotation reset. Built contacts go through <see cref="RowAssembler"/> and the solver kernel test
/// interface; the captured run through the engine's row substep.</summary>
public sealed class ContactObservationsTests
{
    private const float Step = 1f / 480f;

    /// <summary>One work (slot 7) that releases on every target once, as L1's table releases each work at most once per target.</summary>
    private sealed class Releases(float targetSpeed) : IContactWorkReleases
    {
        private readonly HashSet<SimBody> _released = [];

        public bool TryRelease(ContactPoint point, float approach, out ContactWorkRelease release)
        {
            release = new(7, 0, targetSpeed);
            return targetSpeed > 0f && _released.Add(point.A.Motion == RigidMotionKind.Dynamic ? point.A : point.B);
        }
    }

    /// <summary>A free 1 kg body (slot 1) 0.1 mm into a static floor (slot 0), its contact point at its centre of mass, sliding at 3 m/s
    /// along x and closing at 0.5 m/s, friction 0.5; kicked to <paramref name="kick"/> m/s from a 20 J store when positive. Solves
    /// one substep and returns the assembler, the passes, the body and the floor.</summary>
    private static (RowAssembler Assembler, RowTable Table, SubstepPasses Passes, SimBody Body, SimBody Floor) Solve(float kick)
    {
        var floor = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = Vector3.One, Vx = 3, Vy = -.5f, V0 = new(3f, -.5f, 0f), BodySlot = 1 };
        WorkshopCollisionKernels.UpdateDynamicFrame(body);
        var point = new ContactPoint { A = body, B = floor, ColA = new() { Index = 0, Friction = .5f, Body = body },
            ColB = new() { Index = 1, Friction = .5f, Body = floor }, Ny = 1, Gap = -.0001f,
            Px = body.CentreOfMass.X, Py = body.CentreOfMass.Y, Pz = body.CentreOfMass.Z };
        var assembler = new RowAssembler();
        var table = new RowTable(); var bodies = new RowBodyTable();
        assembler.Assemble(table, bodies, new() { BodySlots = 2, DynamicBodies = [body], Contacts = [point],
            ContactWorks = kick > 0f ? new Releases(kick) : null }, Step);
        var payers = new LedgerPayers();
        payers.AddStore(20f, 20f);
        new BudgetResolver().Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        body.Vx = bodies.Velocity[0].X; body.Vy = bodies.Velocity[0].Y; body.Vz = bodies.Velocity[0].Z;
        return (assembler, table, passes, body, floor);
    }

    // A contact point's committed normal impulse is its normal row's plus its kick's, and its approach is its normal row's substep-start
    // approach (failure excluded: a trigger, load sensor or integrity sample reading zero after the old solvers stop writing it, or a
    // kick missing from its contact's impulse). The 1 kg body closing at 0.5 m/s, unkicked and kicked to 3 m/s: the point's impulse is
    // the body's normal momentum change (contact rows alone act on it), about 0.45 N·s unkicked and 3.5 N·s kicked, both as the
    // largest impulse, and its approach is −0.5 m/s.
    [Theory]
    [InlineData(0f)]
    [InlineData(3f)]
    public void APointsImpulseIsItsNormalRowsWithItsKickAndItsApproachTheRowsOwn(float kick)
    {
        var (assembler, table, passes, body, _) = Solve(kick);
        var point = Assert.Single(assembler.SortedContacts);
        ContactObservations.CommitPoints(assembler.SortedContacts, assembler.ContactNormalRows, assembler.ContactReleases, table,
            passes.Impulse);
        var momentum = body.Vy - -.5f;
        Assert.True(momentum > (kick > 0f ? 3f : .4f), $"normal momentum change {momentum} N·s");
        // The point's impulse within 1 % of the normal momentum change it produced.
        Assert.Equal(momentum, point.LambdaN, .01f * momentum);
        Assert.Equal(point.LambdaN, point.MaxImpulse);
        Assert.Equal(-.5f, point.RelVel, 1e-6f);
    }

    // A body's work window gains exactly the contact impulses that acted on it (failure excluded: retention and transmission work
    // reading an empty or doubled window once the old solvers stop accumulating it, or a static body's entry written). The kicked and
    // unkicked contact: the body's window translational impulse is its momentum change from (3, −0.5, 0) m/s within 1 %, its angular
    // impulse 0 (the point is at its centre of mass), and the static floor's window stays empty.
    [Theory]
    [InlineData(0f)]
    [InlineData(3f)]
    public void ABodysWindowGainsTheContactImpulsesThatActedOnIt(float kick)
    {
        var (_, table, passes, body, floor) = Solve(kick);
        ContactObservations.AccumulateWindows(table, passes.Impulse, [floor, body]);
        var change = body.LinearVelocity - new Vector3(3f, -.5f, 0f);
        Assert.Equal(change.X, body.WindowContactTranslationalImpulse.X, .01f * change.Length());
        Assert.Equal(change.Y, body.WindowContactTranslationalImpulse.Y, .01f * change.Length());
        Assert.Equal(0f, body.WindowContactTranslationalImpulse.Z);
        Assert.Equal(Vector3.Zero, body.WindowContactAngularImpulse);
        Assert.Equal((Vector3.Zero, Vector3.Zero), (floor.WindowContactTranslationalImpulse, floor.WindowContactAngularImpulse));
    }

    // The row substep records each body's substep-start pose for its displacement (failure excluded: CommitMotion's displacement read
    // from a stale pose once the replaced PrepareContacts no longer writes it). A free 1 kg box falling from rest for one 120 Hz tick of
    // four row substeps of the production step: its last substep-start centre of mass is the committed centre less one substep of its
    // committed velocity, within 0.01 mm (a pose one substep older is 0.17 mm away); its substep-start rotation is its unturned rotation.
    [Fact]
    public void TheRowSubstepRecordsTheSubstepStartPose()
    {
        var scene = new LawScene(bench: false);
        scene.Box(new(0f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        world.Step(1, prepare: e => engine = e);
        var body = Assert.Single(engine.CapturedSources.DynamicBodies);
        Assert.True(body.LinearVelocity.Y < -.08f, $"the box fell at {body.LinearVelocity.Y} m/s");
        Assert.Equal(body.CentreOfMass.Y - Step * body.LinearVelocity.Y, body.Cm0.Y, 1e-5f);
        Assert.Equal(body.Rotation, body.Q0);
    }

    // Each row tick starts its bodies' tick rotation from their committed rotation (failure excluded: a tick's relative rotation
    // accumulated over two ticks). A free box spinning at 2 rad/s about y with no gravity, stepped two production ticks: the second
    // tick's start rotation is the rotation the first tick committed to the world.
    [Fact]
    public void EachRowTickStartsItsBodiesTickRotationAtTheirCommittedRotation()
    {
        var scene = new LawScene(bench: false);
        var box = scene.Box(new(0f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino, angular: new(0f, 2f, 0f), gravity: 0f);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var committed = Quaternion.Identity;
        world.Step(2, (tick, state) => { if (tick == 1) committed = state[box].Rotation; }, prepare: e => engine = e);
        var body = Assert.Single(engine.CapturedSources.DynamicBodies);
        Assert.NotEqual(Quaternion.Identity, committed);
        Assert.Equal(committed, body.TickStartRotation);
        Assert.NotEqual(committed, body.Rotation);
    }
}
