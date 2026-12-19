using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The engine state the row path carries between substeps and ticks outside the world bytes (story ENGINE-ROW-KERNEL): the
/// warm store (<see cref="RowWarmStore"/>), the capture reactions (<see cref="CaptureReactions"/>) and the chamber departures
/// (<see cref="ChamberDepartures"/>); the shaft allowances' contract is in <c>ShaftPaidJetAllowanceTests</c>. Each keeps what a
/// committed tick ended with (<c>Keep</c>, on the device's commit) and rolls a discarded candidate back to it (<c>Discard</c>, on the
/// device's discard), so a retry starts from the committed world's own state; <c>Clear</c> forgets everything, at the engine's Reset.
/// The Runs of <c>DeviceDiscardRetryTests</c> observe that a discarded candidate's own state does not reach its retry (the warm
/// store's on the Conveyor rig, the departure a discarded release began on the Cannon rig), and its keep phases observe the warm
/// store's Coulomb-block <c>Keep</c> (the rolling Bowling ball), the chamber departures' <c>Keep</c> and the restore of a departure the
/// discarded candidate ended (Cannon rig, phase 5). The Runs here observe the capture reactions on a cart-mounted source through the
/// transport's own discard and commit, and the live warm store and capture reactions forgotten by the Reset of a reused engine (the
/// law harness's <c>LawWorld.Step</c>); the live shaft allowance's is observed by
/// <c>ShaftPaidJetAllowanceTests.AShaftPaidJetSpendsOnlyItsShaftsPreviousSubstepAndItsAllowanceExpires</c> and the live chamber
/// departures' by <c>FiniteWorkActuatorRowTests.ResetEndsADepartureAndTheNextRunFires</c>. The built tests keep the halves no Run
/// observes, each with its reason:
/// <list type="bullet">
/// <item>A kept copy forgotten by <c>Clear</c>: the only production caller of the engine's Reset, and so of these <c>Clear</c> calls,
/// is transport Initialize on a fresh engine (<c>BrowserGpuTransport.cs:29</c>); Reset re-admits the construction and the transport
/// installs the admission's fresh engine (<c>:52</c>, <c>:112</c>). The law harness resets a reused engine
/// (<c>WorkshopPhysicsLawTests.cs:547</c>) but never keeps, so no Run stages a kept copy before a <c>Clear</c>. Only
/// <c>ResetForgetsAKeptCaptureReaction</c> is an owner-approved exception (17 December 2026, "Keep until C"); the three older
/// kept-<c>Clear</c> Facts, <c>ResetForgetsTheKeptWarmStates</c>, <c>ResetForgetsAKeptDeparture</c> and
/// <c>ShaftPaidJetAllowanceTests.ClearForgetsAKeptAllowance</c>, rest on this stated condition and are routed to sub-slice C, which
/// rules on that Reset (deferred-work.md#carried-state-reachability).</item>
/// <item>The warm store's exact-row states: no Run shows them (test note below; kept built by the owner's ruling of 17 December
/// 2026, "Keep the built test").</item>
/// </list></summary>
public sealed class CarriedStateRollbackTests(ITestOutputHelper output)
{
    /// <summary>The capture cart's solid material, a literal (restitution 0.05, bounce threshold 0.1 m/s, friction 0.6, no rolling
    /// resistance), not a catalogue part's.</summary>
    private static readonly LawMaterial Solid = new(.05f, .1f, .6f, 0f);

    private static (RowTable Table, int Row, int Block) Rows()
    {
        var table = new RowTable();
        var row = table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, 1, 0, 0, 0), new(RowSourceTable.Joints, 1, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax);
        var block = table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, 9, 0, 0),
            new(RowSourceTable.ContactPairs, 0, 9, 0, 0), RowSoftness.Rigid, RowBoundKind.Coulomb, RowPasses.Relax);
        table.PatchNormal[block] = Vector3.UnitY;
        return (table, row, block);
    }

    /// <summary>Commits one substep of warm states: the block's first row impulse <paramref name="value"/>, and the row at its upper
    /// bound when <paramref name="value"/> exceeds 1 N·s, at its lower bound otherwise.</summary>
    private static void Substep(RowWarmStore store, RowTable table, int row, int block, float value)
    {
        store.CommitRow(table, row, true, value > 1f ? BoxSide.Upper : BoxSide.Lower);
        store.CommitBlock(table, block, [value, 0f, 0f], 10f);
        store.EndSubstep();
    }

    /// <summary>Each moving body's velocity matches the fresh Run's within the Untouched Motion bound, 10⁻³ m/s, and its spin within
    /// 10⁻³ m/s ÷ r_b, r_b (<paramref name="reach"/>) its largest distance from its centre of mass to a collider point, so its spin's
    /// surface speed is held to the same 10⁻³ m/s.</summary>
    private void AssertMatches(string phase, string name, LawBody actual, LawBody fresh, float reach, string defect)
    {
        var linear = (actual.Velocity - fresh.Velocity).Length();
        var angular = (actual.Angular - fresh.Angular).Length();
        output.WriteLine($"{phase}, {name}: velocity {actual.Velocity} against the fresh Run's {fresh.Velocity}, gap {linear:E3} m/s; " +
            $"spin gap {angular:E3} rad/s");
        Assert.True(linear <= 1e-3f, $"{phase}, {name}: velocity differs from a fresh Run's by {linear:E3} m/s (bound 1.0E-003); {defect}");
        Assert.True(angular <= 1e-3f / reach,
            $"{phase}, {name}: spin differs from a fresh Run's by {angular:E3} rad/s (bound {1e-3f / reach:E3}); {defect}");
    }

    // A discarded candidate leaves no exact row's warm state, and a committed one keeps its own (failure excluded: a retried tick's
    // exact solve started from the discarded attempt's active set, or a committed tick's lost). The row at its lower bound kept; a
    // candidate commits it at its upper bound; discarded, the row reads its lower bound; kept, its upper bound. The Coulomb blocks' warm
    // impulses are observed on Runs and are not asserted here: a no-op Keep by DeviceDiscardRetryTests.cs:533 (the rolling Bowling
    // ball's retried spin), a Keep that drops the live store by its sticking control (:529), and a discarded candidate's by its
    // Conveyor rig. Not observed by a Run: an exact row's warm state is only the exact solve's starting working set and bound side
    // (SubstepPasses.cs:458-460, IslandKernel.cs:207-211), not an impulse. A converged solve returns the unique minimiser of its strictly
    // convex face problem from any starting set (ExactRowSolver.cs:962-1003), and the stop rule restarts cold, λ = 0 and v = v*
    // (:1455-1458), so a wrong or missing Keep could change a result only by moving a solve across its work cap (:1231) or into a stall,
    // which no Run stages. Kept built by the owner's ruling of 17 December 2026 ("Keep the built test").
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWarmStoreKeepsACommittedTickAndRollsBackADiscardedOne(bool commit)
    {
        var expected = commit ? BoxSide.Upper : BoxSide.Lower;
        var (table, row, block) = Rows();
        var store = new RowWarmStore();
        Substep(store, table, row, block, 1f);
        store.Keep();
        Substep(store, table, row, block, 2f);
        if (commit) store.Keep(); else store.Discard();
        Assert.True(store.TryRow(table, row, out var warm));
        Assert.Equal(expected, warm.Side);
    }

    // Clear forgets the kept warm states too (failure excluded: a world warm-started from a copy kept before the engine's Reset). Warm
    // states kept (precondition: the row and the block are found), then Clear: the live exact row is not found; then Discard (which
    // rebuilds the live states from the kept copy): no row or block is found, so the kept copy went. The live Coulomb block's half is a
    // Run's: AResetForgetsTheWarmStoreASlidingBallLeftOnItsBelt. The live exact row's half no Run shows (an exact row's warm state is
    // only its solve's starting set, TheWarmStoreKeepsACommittedTickAndRollsBackADiscardedOne), kept built by the owner's ruling of
    // 17 December 2026 ("Keep the built test"). The kept half: no Run keeps before a Clear (class summary).
    [Fact]
    public void ResetForgetsTheKeptWarmStates()
    {
        var (table, row, block) = Rows();
        var store = new RowWarmStore();
        Substep(store, table, row, block, 1f);
        store.Keep();
        Assert.True(store.TryRow(table, row, out _) && store.MatchBlock(table, block) >= 0,
            "precondition: the kept substep's row and block are not stored");
        store.Clear();
        Assert.False(store.TryRow(table, row, out _));
        store.Discard();
        Assert.False(store.TryRow(table, row, out _));
        Assert.Equal(-1, store.MatchBlock(table, block));
    }

    /// <summary>The capture-cart rig, zero gravity: a store-paid airflow source (2 N at 5 m/s, 20 W, from a full 100 J store, along +x)
    /// on a free 1 kg cart (a 0.2 m box) on a frictionless prismatic guide along +x, 2 m from a rotor (a 10 kg sphere of radius 0.05 m,
    /// axial inertia 1000 kg·m², so the row's work barely turns it) on a continuous hinge along x owned by a static support, under a
    /// rotary capture of response 2 rad/s/N, p_max 0.5 m/rad, cut-in 1 N and Ω_max 10 rad/s with one sample at the rotor's centre.
    /// r_b: the cart's half-diagonal √3 × 0.1 m; the rotor's 0.05 m. <paramref name="reversed"/> declares the rotor and its hinge
    /// before the cart and its guide.</summary>
    private static (LawWorld World, GpuBodyId Cart, GpuBodyId Rotor) CaptureCart(bool reversed)
    {
        var scene = new LawScene(false);
        var slide = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f); // a prismatic's slide axis, local y, onto +x
        var hingeAxis = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f); // a revolute's axis, local z, onto +x
        GpuBodyId cart = default, rotor = default, support = default;
        RevoluteConstraintId hinge = default;
        LawScene.InOrder(reversed,
            () =>
            {
                var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
                cart = scene.Box(new(0f, 5f, 0f), new(.1f), 1f, Solid, gravity: 0f);
                scene.Prismatic(anchor, cart, new(new(0f, 0f, 1f), slide), new(Vector3.Zero, slide), -10f, 10f, 0f, 0f,
                    ConnectedCollision.Disabled);
            },
            () =>
            {
                support = scene.StaticBox(new(2f, 5f, 0f), new(.05f));
                rotor = scene.Sphere(new(2f, 5f, 0f), .05f, 10f, Solid, default, default, 0f, 0f);
                scene.DeclareMassFrame(rotor, new(1000f));
                scene.Own(rotor, support);
                hinge = scene.Revolute(support, rotor, new(Vector3.Zero, hingeAxis), new(Vector3.Zero, hingeAxis), -MathF.PI, MathF.PI, 0f,
                    travel: RevoluteTravel.Continuous);
            });
        scene.RotaryCapture(support, support, hinge, 2f, .5f, 1f, 10f, null, [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var store = scene.EnergyStore(cart, 100f, 100f);
        scene.Airflow(cart, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2f, 5f, power: 20f);
        return (scene.Admit(), cart, rotor);
    }

    /// <summary>A transport that has admitted <paramref name="world"/> as a Run (the production entry) and committed the admission.</summary>
    private static async Task<BrowserGpuTransport> Admitted(LawWorld world)
    {
        var transport = new BrowserGpuTransport(new EventRingPublication());
        await transport.Initialize();
        await transport.Stage(world.Admitted, WorkshopGpuOperation.Admit, PhysicsTickInputs.Admission);
        Commit(transport);
        return transport;
    }

    /// <summary>Stages the transport's next tick and returns a copy of its candidate world.</summary>
    private static async Task<byte[]> StageTick(BrowserGpuTransport transport, PhysicsTickInputs inputs)
    {
        await transport.Stage(ReadOnlyMemory<byte>.Empty, WorkshopGpuOperation.Advance, inputs);
        return transport.Read().World.ToArray();
    }

    private static void Commit(BrowserGpuTransport transport)
    {
        transport.PrepareEvents(EventRingBuffer.Batch(new(1, EventRingBuffer.SlotBytes, 1, 0), []));
        transport.Commit();
    }

    // The capture reaction is carried only into the ticks it belongs to (Multi-Domain §4, Reaction: the row's driving part recorded at
    // L8 as the blade impulse and applied in the next substep as a pair on the rotor and the nozzle; ENGINE-ROW-KERNEL acceptance,
    // epics :4652): a discarded candidate's does not reach its retry, a committed tick's does, and an engine's Reset forgets it. The
    // capture-cart rig, its cart the nozzle, so each substep's pair recoils the cart along −x by the blade impulse over 1 kg.
    // Prediction (catalogue-free literals of the rig): R₀ = 2 N (the source's force, under its 20 W ÷ 5 m/s), Ω = 2 rad/s/N × 2 N =
    // 4 rad/s, the branch still pushing at p_max (slip 5 − 0.5 × 4 = 3 m/s), b = 0.5 × 2 ÷ 4 = 0.25 N·m·s; the rotor at rest, the row
    // drives at its bound b·Ω·h = 1 N·m × h and L8 records the blade impulse 1 N·m × h ÷ 0.5 m/rad = 2 N × h = 4.17 × 10⁻³ N·s, the
    // same in every substep of the first two ticks (the 1000 kg·m² rotor reaches 2 × 10⁻⁵ rad/s; the receding cart, under 0.03 m/s,
    // lowers the demand under 1 %), and the pair's work, under 0.2 mJ, stays inside the row's unspent share, about 8 mJ, so it is never
    // scaled. A Run's first substep has no record, so tick 1 recoils the cart by three pairs, 1.25 × 10⁻² m/s, and tick 2 by four,
    // 1.67 × 10⁻² m/s. Each phase compares a retry or reset Run with a fresh Run of the same ticks within the Untouched Motion bound:
    // - Discard: the reused transport stages tick 1 and discards it (control: the candidate's cart recoiled by more than 6 × 10⁻³ m/s,
    //   three substeps each over twice the bound; predicted 1.25 × 10⁻² m/s), then stages and commits tick 1. Failure: a Discard that
    //   keeps the candidate's last blade impulse applies it in the retry's first substep, which has none, and the retried cart recoils
    //   4.17 × 10⁻³ m/s more than the fresh Run's.
    // - Keep: it then stages tick 2, discards it and stages and commits tick 2 (control: the fresh Run's tick 2 recoiled the cart by
    //   more than its tick 1 did, by over 2 × 10⁻³ m/s, so a committed tick's first substep carries the previous tick's last blade
    //   impulse; predicted 4.17 × 10⁻³ m/s). Failure: a no-op Keep leaves no kept record, so the discard restores none and the retry's
    //   first substep applies no pair, the cart recoiling 4.17 × 10⁻³ m/s less than the fresh Run's.
    // - Reset: a law-harness engine runs the world 2 ticks (control: its tick 2 recoiled the cart by more than its tick 1, by over
    //   2 × 10⁻³ m/s, as above), then runs it again from its admission on the same engine, whose Reset clears the live record. The law
    //   harness never keeps, so this observes the live record only; ResetForgetsAKeptCaptureReaction holds the kept copy's Clear.
    //   Failure: a Reset that keeps the live record applies tick 2's last blade impulse in the new Run's first substep, the cart's first
    //   tick recoiling 4.17 × 10⁻³ m/s more than a fresh engine's.
    // Each failure is over four times the 10⁻³ m/s bound. The rotor is held to its bound too (its spin gains nothing from the pair, whose
    // moment about the hinge reacts into the base). Run in forward and reverse declaration order (epics :4651).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACaptureReactionLeavesNoDiscardedTickKeepsACommittedOneAndEndsAtReset(bool reversed)
    {
        const string discardDefect = "defect: a Discard that keeps the candidate's last blade impulse recoils the retried cart " +
            "4.17E-003 m/s more; correct: the fresh Run's";
        const string keepDefect = "defect: a no-op Keep leaves the retry's first substep without the committed tick's blade impulse, " +
            "the cart recoiling 4.17E-003 m/s less; correct: the fresh Run's";
        const string resetDefect = "defect: a Reset that keeps the live blade impulse recoils the new Run's cart 4.17E-003 m/s more in " +
            "its first tick; correct: a fresh engine's";
        var (world, cart, rotor) = CaptureCart(reversed);
        var cartReach = MathF.Sqrt(3f) * .1f;
        const float rotorReach = .05f;
        // Each staged tick composes from the committed world before it, as the device does; an attempt and its retry advance from the
        // same committed world, so the retry stages exactly its attempt's inputs.
        var held = world.Held(false);
        PhysicsTickInputs After(byte[] committed) => world.Inputs(committed, held);
        LawBody Read(byte[] bytes, GpuBodyId body) => LawState.Read(world.Scene, bytes, body);
        void Matches(string phase, byte[] actual, byte[] fresh, string defect)
        {
            AssertMatches(phase, "cart", Read(actual, cart), Read(fresh, cart), cartReach, defect);
            AssertMatches(phase, "rotor", Read(actual, rotor), Read(fresh, rotor), rotorReach, defect);
        }
        var fresh = await Admitted(world);
        var reused = await Admitted(world);
        try
        {
            var first = await StageTick(fresh, After(world.Admitted));
            Commit(fresh);
            var second = await StageTick(fresh, After(first));
            Commit(fresh);
            var candidate = await StageTick(reused, After(world.Admitted));
            reused.Discard();
            var retried = await StageTick(reused, After(world.Admitted));
            Commit(reused);
            var recoil = Read(candidate, cart).Velocity.X;
            output.WriteLine($"discard control: the candidate's cart at {recoil:E4} m/s");
            Assert.True(recoil < -6e-3f, $"control: the candidate recoiled the cart to {recoil} m/s, predicted -1.25E-002 m/s");
            Matches("a discarded first tick's retry", retried, first, discardDefect);
            _ = await StageTick(reused, After(retried));
            reused.Discard();
            var retriedKept = await StageTick(reused, After(retried));
            Commit(reused);
            var (one, two) = (Read(first, cart).Velocity.X, Read(second, cart).Velocity.X);
            output.WriteLine($"keep control: the fresh Run's cart at {one:E4} m/s after tick 1 and {two:E4} m/s after tick 2");
            Assert.True(two - one - one < -2e-3f,
                $"control: the fresh Run's tick 2 recoiled the cart by {one - two} m/s, its tick 1 by {-one} m/s; predicted 4.17E-003 m/s more");
            Matches("a discarded kept tick's retry", retriedKept, second, keepDefect);
        }
        finally
        {
            fresh.Dispose();
            reused.Dispose();
        }
        var engine = new WorkshopPhysicsEngine();
        var ticks = new float[2];
        world.Step(2, (tick, state) => ticks[tick - 1] = state[cart].Velocity.X, engine: engine);
        output.WriteLine($"reset control: the law Run's cart at {ticks[0]:E4} m/s after tick 1 and {ticks[1]:E4} m/s after tick 2");
        Assert.True(ticks[1] - ticks[0] - ticks[0] < -2e-3f,
            $"control: the law Run's tick 2 recoiled the cart by {ticks[0] - ticks[1]} m/s, its tick 1 by {-ticks[0]} m/s; predicted 4.17E-003 m/s more");
        var reset = world.Step(1, engine: engine);
        var clean = world.Step(1);
        AssertMatches("the first tick after Reset", "cart", reset[cart], clean[cart], cartReach, resetDefect);
        AssertMatches("the first tick after Reset", "rotor", reset[rotor], clean[rotor], rotorReach, resetDefect);
    }

    // Clear forgets a kept capture reaction too (failure excluded: a Run's first substep pushing a nozzle and rotor with a blade impulse
    // kept from before the engine's Reset). A capture's blade impulse recorded (precondition: its record is positive) and kept, then
    // Clear, then Discard (which rebuilds the live records from the kept copy): 0, so the kept copy went. The live half, Keep and
    // Discard are the Run ACaptureReactionLeavesNoDiscardedTickKeepsACommittedOneAndEndsAtReset's; the kept half: no Run keeps before a
    // Clear (class summary). An owner-approved exception (17 December 2026, "Keep until C"): it goes, with the three older kept-Clear
    // Facts, when sub-slice C rules on the transport's Reset of a fresh engine (deferred-work.md#carried-state-reachability).
    [Fact]
    public void ResetForgetsAKeptCaptureReaction()
    {
        const uint declaration = 3;
        var table = new RowTable();
        var source = ((ulong)RowSourceStep.Airflow << 32) | declaration;
        var r = table.Add(new(RowFamily.DeclaredRow, RowSourceTable.RowSources, source, 0, 0, 0),
            new(RowSourceTable.RowSources, source, 0, 0, 0), RowSoftness.Declared, RowBoundKind.BudgetResolved, RowPasses.Relax);
        var reactions = new CaptureReactions();
        reactions.Emit(declaration, 1f, 1f, []);
        var impulses = new float[table.Count];
        impulses[r] = 1f;
        reactions.Commit(table, impulses, new float[table.Count]);
        Assert.True(reactions.BladeImpulse(declaration) > 0f, "precondition: the capture recorded a blade impulse");
        reactions.Keep();
        reactions.Clear();
        reactions.Discard();
        Assert.Equal(0f, reactions.BladeImpulse(declaration));
    }

    /// <summary>The held-belt rig: a static carrier (a box 0.2 × 2 × 2 m turned so its +x face, its top at y = 0.1 m, faces up) whose top
    /// face is a driven surface along its local +y (world x), 0.1 m of travel per radian of a drum (a 0.1 kg sphere of radius 0.05 m,
    /// declared inertia 10⁻⁴ kg·m², zero gravity) on a continuous Revolute to the carrier, the drum's supplied drive holding it at
    /// 0 rad/s (5 N·m, rated 10 rad/s, on a 100 W source); a 1 kg ball of radius 0.1 m (declared inertia 2/5 × 1 kg × (0.1 m)² =
    /// 0.004 kg·m²) resting on the face, sliding along +x at 1 m/s when <paramref name="sliding"/>; pair μ = 0.5, e = 0, no rolling
    /// resistance. r_b: the ball's 0.1 m, the drum's 0.05 m. <paramref name="reversed"/> declares the bodies in the opposite order.</summary>
    private static (LawWorld World, GpuBodyId Ball, GpuBodyId Drum) HeldBelt(bool sliding, bool reversed)
    {
        var scene = new LawScene(bench: false);
        var upward = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f); // the carrier's local +x face onto +y
        var grip = new LawMaterial(0f, .1f, .5f, 0f);
        var drumAt = new Vector3(0f, -3f, 0f);
        GpuBodyId carrier = default, drum = default, ball = default, battery = default;
        LawScene.InOrder(reversed,
            () => carrier = scene.StaticBox(Vector3.Zero, new(.1f, 1f, 1f), upward, grip),
            () => drum = scene.Sphere(drumAt, .05f, .1f, grip, Vector3.Zero, Vector3.Zero, 0f, 0f),
            () => ball = scene.Sphere(new(0f, .2f, 0f), .1f, 1f, grip, sliding ? Vector3.UnitX : Vector3.Zero, Vector3.Zero, 0f,
                LawScene.Gravity),
            () => battery = scene.StaticBox(new(3f, 0f, 0f), new(.1f)));
        scene.DeclareMassFrame(drum, new(1e-4f));
        scene.DeclareMassFrame(ball, new(.004f));
        var shaft = scene.Revolute(carrier, drum,
            new(Vector3.Transform(drumAt, Quaternion.Conjugate(upward)), Quaternion.Conjugate(upward)), ConstraintFrame.Identity,
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.DrivenSurface(carrier, shaft, Vector3.UnitY, .1f);
        scene.RevoluteDrive(shaft, 0f, 5f, 10f);
        scene.Consumer(carrier, scene.Source(battery), SupplyConsumer.Revolute(shaft));
        return (scene.Admit(), ball, drum);
    }

    // An engine's Reset forgets the live warm store (Physics Core §5.6 item 3; failure excluded: a Run's first ticks warm-started with
    // friction from before the Reset, a resting ball pushed along its belt by a patch impulse no contact of its own Run carried). The
    // held-belt rig: a law-harness engine runs the sliding world 2 ticks, then the resting world (the same declarations, so the same
    // pair and patch normal) 1 tick on the same engine, whose Reset clears the store; the ball's and drum's velocities after that tick
    // match a fresh engine's within the Untouched Motion bound. The law harness never keeps, so this observes the live store only;
    // ResetForgetsTheKeptWarmStates holds the kept copy's Clear. A ball resting on static ground could not show a stale patch: its one
    // projected block update converges whatever its start. Here the drum's exact drive row takes back the drum's share of each update.
    // Prediction: the ball's mobility at its contact along the belt a = 1/1 kg + (0.1 m)² ÷ 0.004 kg·m² = 3.5 kg⁻¹, the drum's
    // c = (0.1 m/rad)² ÷ 10⁻⁴ kg·m² = 100 kg⁻¹, so the substep's one projected sweep removes q = a ÷ (a + c) = 0.034 of a patch error and
    // the drive's exact re-solve returns the drum's part. Sliding at 1 m/s, the patch is at its Coulomb cap μ·m·g·h = 0.5 × 1 kg ×
    // 9.81 m/s² × (1/480 s) = 1.02 × 10⁻² N·s from the second substep, so after 2 ticks the ball still slides at about
    // 1 − 8 × 3.5 kg⁻¹ × 1.02 × 10⁻² N·s = 0.72 m/s (control: between 0.36 and 0.86 m/s, so the store holds the capped patch impulse;
    // 0.86 m/s is the midpoint to the 1 m/s a frictionless contact would keep, 0.36 m/s the midpoint to a stopped ball) and the drum
    // is held (control: under 1 rad/s, the belt's surface under 0.1 m/s, where an unheld drum would spin up to about 80 rad/s; held, the
    // drum's share is taken back and the q coupling holds). Failure: a Reset that keeps the live store warm-starts the resting ball's
    // patch with 1.02 × 10⁻² N·s; each substep keeps λ_k = (1 − q)·λ_{k−1} − u_{k−1} ÷ (a + c) of it, u the contact's slip, so the
    // patch pushes 0.99, 0.92, 0.83 and 0.70 × 10⁻² N·s over the tick, 3.4 × 10⁻² N·s, and the ball ends the tick 3.4 × 10⁻² m/s and
    // 0.86 rad/s off a fresh engine's, at rest (bounds 10⁻³ m/s and 10⁻² rad/s). Run in forward and reverse declaration order
    // (epics :4651).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AResetForgetsTheWarmStoreASlidingBallLeftOnItsBelt(bool reversed)
    {
        const string defect = "defect: a Reset that keeps the live warm store pushes the resting ball with the sliding patch's " +
            "1.02E-002 N·s, ending the tick 3.4E-002 m/s and 0.86 rad/s off; correct: a fresh engine's, at rest";
        var (sliding, ball, drum) = HeldBelt(true, reversed);
        var (resting, _, _) = HeldBelt(false, reversed);
        var surfaces = resting.Scene.DrivenSurfaces.ToArray();
        var engine = new WorkshopPhysicsEngine(surfaces);
        var before = sliding.Step(2, supplied: true, engine: engine);
        var slip = before[ball].Velocity.X + before[ball].Angular.Z * .1f;
        var held = before[drum].Angular.Z;
        output.WriteLine($"warm control: after 2 sliding ticks the contact slips at {slip:F4} m/s; the drum turns at {held:E3} rad/s");
        Assert.True(slip > .36f && slip < .86f,
            $"control: the ball slips at {slip} m/s after 2 ticks, predicted 0.72 m/s (frictionless: 1 m/s)");
        Assert.True(MathF.Abs(held) < 1f, $"control: the drum turns at {held} rad/s, predicted 0 (held by its drive)");
        var reset = resting.Step(1, supplied: true, engine: engine);
        var fresh = resting.Step(1, supplied: true, engine: new WorkshopPhysicsEngine(surfaces));
        AssertMatches("the first tick after Reset", "ball", reset[ball], fresh[ball], .1f, defect);
        AssertMatches("the first tick after Reset", "drum", reset[drum], fresh[drum], .05f, defect);
    }

    // Clear forgets a kept departure too (failure excluded: a launcher held Busy after Reset by a departure kept from before it).
    // Region 0 departing, kept; Clear, then Discard: region 0 is not departing. Clear's live half, region 0 not departing straight
    // after Clear, is observed on a Run by FiniteWorkActuatorRowTests.ResetEndsADepartureAndTheNextRunFires (the engine's Reset,
    // FiniteWorkActuatorRowTests.cs:442, during a departure; the next Run's first request reads Fired, :444). The kept half: the only
    // production caller is transport Initialize on a fresh engine; no law-harness Run stages a kept departure before its reset (the
    // law harness never keeps). Keep, and Discard's drop of a departure the candidate began and restore of one it ended, are the
    // Cannon rig's (DeviceDiscardRetryTests, phases 1 and 5).
    [Fact]
    public void ResetForgetsAKeptDeparture()
    {
        var departures = new ChamberDepartures();
        departures.Begin(0, 5);
        departures.Keep();
        departures.Clear();
        departures.Discard();
        Assert.False(departures.IsDeparting(0));
    }
}
