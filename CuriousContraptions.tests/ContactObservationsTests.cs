using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The row path's producers of what only the replaced solvers write today (story ENGINE-ROW-KERNEL; Physics Core §4 step 8):
/// each contact point's committed normal impulse and approach (<see cref="ContactObservations.CommitPoints"/>), which triggers,
/// <c>ContactWork</c> events, contact-load sensors and integrity samples read; each dynamic body's work-window contact impulses
/// (<see cref="ContactObservations.AccumulateWindows"/>), which retention and transmission work read; and, in a Run, the motion
/// record's substep-start poses and the tick's rotation reset. Built contacts go through <see cref="RowAssembler"/> and the solver
/// kernel test interface.</summary>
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
    /// along x and moving at <paramref name="normalSpeed"/> m/s along the floor's normal (negative closing), friction 0.5; kicked to
    /// <paramref name="kick"/> m/s from a 20 J store when positive. Solves one substep and returns the assembler, the passes, the body
    /// table, the body and the floor.</summary>
    private static (RowAssembler Assembler, RowTable Table, SubstepPasses Passes, RowBodyTable Bodies, SimBody Body, SimBody Floor) Solve(
        float kick, float normalSpeed = -.5f)
    {
        var floor = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = Vector3.One, Vx = 3, Vy = normalSpeed, V0 = new(3f, normalSpeed, 0f), BodySlot = 1 };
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
        return (assembler, table, passes, bodies, body, floor);
    }

    // A contact point's committed normal impulse is its normal row's plus its kick's, and its approach is its normal row's substep-start
    // approach (failure excluded: a trigger, load sensor or integrity sample reading zero after the old solvers stop writing it, or a
    // kick missing from its contact's impulse). The 1 kg body closing at 0.5 m/s, kicked to 3 m/s: the point's impulse is the body's
    // normal momentum change (contact rows alone act on it), about 3.5 N·s, as the largest impulse, and its approach is −0.5 m/s.
    // The unkicked impulse is read in a Run, by the integrity sample of GasRuntimeTests. Owner-delegated exception (coordinator,
    // 19 December 2026): the kicked impulse's Run consumer is that integrity sample, behind a gas-store bundle; the staging attempt, a
    // retained head driven into a static launcher's contact work, released Passive with no kick (run log E6).
    [Theory]
    [InlineData(3f)]
    public void APointsImpulseIsItsNormalRowsWithItsKickAndItsApproachTheRowsOwn(float kick)
    {
        var (assembler, table, passes, bodies, body, _) = Solve(kick);
        var point = Assert.Single(assembler.SortedContacts);
        ContactObservations.CommitPoints(assembler.SortedContacts, assembler.ContactNormalRows, assembler.ContactReleases, table,
            passes.Impulse, bodies, passes.PushVelocity, passes.PushSpin, Step);
        var momentum = body.Vy - -.5f;
        Assert.True(momentum > (kick > 0f ? 3f : .4f), $"normal momentum change {momentum} N·s");
        // The point's impulse within 1 % of the normal momentum change it produced.
        Assert.Equal(momentum, point.LambdaN, .01f * momentum);
        Assert.Equal(point.LambdaN, point.MaxImpulse);
        Assert.Equal(-.5f, point.RelVel, 1e-6f);
    }

    // A body 0.1 mm into the floor and moving clear of it at 0.5 m/s ends the substep beyond the integrity touch margin (end gap > 0):
    // the pose it was moved to opens about 0.5 m/s × 1/480 s ≈ 1 mm against the start gap's −0.1 mm (failure excluded: the touch
    // predicate reading the substep-start gap, so a body moving clear of its face still touches and never re-arms).
    [Theory]
    [InlineData(.5f)]
    public void ABodyMovingClearEndsTheSubstepBeyondTheTouchMargin(float separatingSpeed)
    {
        var (assembler, table, passes, bodies, _, _) = Solve(0f, separatingSpeed);
        var point = Assert.Single(assembler.SortedContacts);
        ContactObservations.CommitPoints(assembler.SortedContacts, assembler.ContactNormalRows, assembler.ContactReleases, table,
            passes.Impulse, bodies, passes.PushVelocity, passes.PushSpin, Step);
        Assert.True(point.EndGap > 0f, $"end gap {point.EndGap} m from a −0.1 mm start, separating at {separatingSpeed} m/s");
    }

    // A body closing at 0.5 m/s and kicked to 3 m/s is moved this substep at Push's velocity, which the kick (a later pass) does not
    // reach. Handed those velocities, CommitPoints puts its end gap far short of the 3 m/s × 1/480 s ≈ 6.2 mm the kicked speed would
    // open; the bound is half of that (failure excluded: CommitPoints reading the body table's committed, kicked velocities instead
    // of the velocities it is handed). The engine's wiring of the integrated velocities has no Run-level effect to observe: a point
    // whose velocity changes after Push carried impulse, so it touches either way.
    [Theory]
    [InlineData(3f)]
    public void AKickedBodyEndsTheSubstepWhereItWasMovedNotWhereItsKickWouldTakeIt(float kick)
    {
        var (assembler, table, passes, bodies, _, _) = Solve(kick);
        var point = Assert.Single(assembler.SortedContacts);
        ContactObservations.CommitPoints(assembler.SortedContacts, assembler.ContactNormalRows, assembler.ContactReleases, table,
            passes.Impulse, bodies, passes.PushVelocity, passes.PushSpin, Step);
        Assert.True(point.EndGap < .5f * kick * Step, $"end gap {point.EndGap} m against the kicked opening {kick * Step} m");
    }

    // A body's work window gains exactly the contact impulses that acted on it (failure excluded: retention and transmission work
    // reading an empty or doubled window once the old solvers stop accumulating it, or a static body's entry written). The kicked
    // contact: the body's window translational impulse is its momentum change from (3, −0.5, 0) m/s within 1 %, its angular impulse 0
    // (the point is at its centre of mass), and the static floor's window stays empty. The unkicked window is read in a Run, by the
    // pushed head's contact work of PrismaticRetentionTests. Owner-delegated exception (coordinator, 19 December 2026): the staging
    // attempt, that retained head driven at 1 m/s into a static launcher whose contact work targets 2 m/s, released Passive with no
    // kick, so no Run reached a kicked window (run log E6).
    [Theory]
    [InlineData(3f)]
    public void ABodysWindowGainsTheContactImpulsesThatActedOnIt(float kick)
    {
        var (_, table, passes, _, body, floor) = Solve(kick);
        ContactObservations.AccumulateWindows(table, passes.Impulse, [floor, body]);
        var change = body.LinearVelocity - new Vector3(3f, -.5f, 0f);
        Assert.Equal(change.X, body.WindowContactTranslationalImpulse.X, .01f * change.Length());
        Assert.Equal(change.Y, body.WindowContactTranslationalImpulse.Y, .01f * change.Length());
        Assert.Equal(0f, body.WindowContactTranslationalImpulse.Z);
        Assert.Equal(Vector3.Zero, body.WindowContactAngularImpulse);
        Assert.Equal((Vector3.Zero, Vector3.Zero), (floor.WindowContactTranslationalImpulse, floor.WindowContactAngularImpulse));
    }

    // The motion record starts each substep's piece at the body's substep-start pose, and each tick turns the body from its committed
    // rotation (failure excluded: a render or passage sensor sampling a falling body one substep behind its real trajectory, as a stale
    // substep-start pose would place it, v·h = 20 mm at 1 s; or a spinning body turning faster each tick, as a tick rotation accumulated
    // over two ticks would turn it). A free 1 kg box falls from rest, spinning at 2 rad/s about y, for 1 s. At every tick its motion
    // record sampled at the tick's middle (after two of its four substeps) lies within 5 mm, the visible offset, of the midpoint of the
    // tick's two committed centres (the trajectory's own sag over a tick, g·(1/120 s)²/8 = 0.09 mm, is far inside it); and after 1 s
    // it has turned 2 rad about y within 1 %.
    [Fact]
    public void AFallingSpinningBoxsMotionRecordFollowsItsTrajectoryAndItTurnsAtItsSpin()
    {
        const float visible = .005f, spin = 2f;
        var scene = new LawScene(bench: false);
        var box = scene.Box(new(0f, 20f, 0f), new(.1f), 1f, LawMaterial.Domino, angular: new(0f, spin, 0f));
        var world = scene.Admit();
        var previous = world.Initial(box).Position.Y;
        var worst = 0f;
        var end = world.Step(world.TicksPerSecond, (tick, state) =>
        {
            var layout = PhysicsGpuAbi.Layout(state.World);
            var motion = PhysicsMotionRead.Decode(state.World.AsSpan(layout.MotionOffset, layout.MotionBytes),
                PhysicsGpuAbi.ReadDynamicBodies(state.World), new((ulong)tick));
            Assert.True(motion.TrySample(box, new((ulong)(4 * tick - 2)), out var middle), $"tick {tick}: the motion record has no sample");
            var current = state[box].Position.Y;
            worst = MathF.Max(worst, MathF.Abs((middle.Cell.Y + middle.Local.Y) / 16f - (previous + current) / 2f));
            previous = current;
        })[box];
        var turned = 2f * MathF.Atan2(end.Rotation.Y, end.Rotation.W);
        Assert.True(worst <= visible, $"the motion record sampled the box {worst * 1000:F3} mm off its tick's trajectory");
        Assert.True(MathF.Abs(turned - spin) <= .01f * spin, $"after 1 s the box has turned {turned:F4} rad at {spin} rad/s");
    }
}
