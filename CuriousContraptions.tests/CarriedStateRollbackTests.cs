using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The engine state the row path carries between substeps and ticks outside the world bytes (story ENGINE-ROW-KERNEL): the
/// rows and their warm values (<see cref="RowTable"/>), the capture reactions (<see cref="CaptureReactions"/>) and the chamber departures
/// (<see cref="ChamberDepartures"/>); the shaft allowances' contract is in <c>ShaftPaidJetAllowanceTests</c>. Each keeps what a
/// committed tick ended with (<c>Keep</c>, on the device's commit) and rolls a discarded candidate back to it (<c>Discard</c>, on the
/// device's discard), so a retry starts from the committed world's own state. Reset re-admits the construction into a fresh engine,
/// which starts with empty stores, so no store has a second forgetting mechanism (deferred-work.md#carried-state-reachability).
/// The Runs of <c>DeviceDiscardRetryTests</c> observe that a discarded candidate's own state does not reach its retry (the warm
/// values' on the Conveyor rig, the departure a discarded release began on the Cannon rig), and its keep phases observe the warm
/// values' <c>Keep</c> for a <c>Coulomb</c> block (the rolling Bowling ball), the chamber departures' <c>Keep</c> and the restore of a
/// departure the discarded candidate ended (Cannon rig, phase 5). The Runs here observe the capture reactions on a cart-mounted source
/// through the transport's own discard and commit. The built tests hold the table's exact rows, whose warm values no Run shows (test
/// note below; kept built by the owner's ruling of 17 December 2026, "Keep the built test").</summary>
public sealed class CarriedStateRollbackTests(ITestOutputHelper output)
{
    /// <summary>The capture cart's solid material, a literal (restitution 0.05, bounce threshold 0.1 m/s, friction 0.6, no rolling
    /// resistance), not a catalogue part's.</summary>
    private static readonly LawMaterial Solid = new(.05f, .1f, .6f, 0f);

    /// <summary>One substep of a built machine through the solver kernel's test interface: a free 1 kg body on each named row, which acts
    /// along x on the body of its own number. The row wants 1 m/s and may give 0.1 N·s, so it ends at its upper bound; with
    /// <paramref name="reversed"/> it wants −1 m/s and ends at its lower. Returns each row's bound side as the substep began, null for a
    /// row that starts cold.</summary>
    private static BoxSide?[] Substep(RowTable table, bool reversed, params uint[] rows)
    {
        const float step = 1f / 480f;
        var bodies = new RowBodyTable();
        foreach (var row in rows.Order())
            bodies.Add(row, 1f, Quaternion.Identity, new(6f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        table.Clear();
        foreach (var row in rows)
        {
            var r = table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, row, 0, 0, 0), new(RowSourceTable.Joints, row, 0, 0, 0),
                RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax);
            table.AddEntry(row, Vector3.UnitX, Vector3.Zero);
            table.TargetPush[r] = table.TargetRelax[r] = reversed ? -1f : 1f;
            (table.Lower[r], table.Upper[r]) = (-.1f, .1f);
        }
        table.Sort();
        BoxSide?[] sides = [.. table.Rows.ToArray().Select(r => table.Warm[r].Kept ? table.Warm[r].Side : (BoxSide?)null)];
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        var passes = new SubstepPasses();
        passes.Push(table, bodies, step, diagnostics);
        passes.Finish(table, bodies, step, diagnostics, new LedgerPayers());
        return sides;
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
    // Conveyor rig. An exact row's committed impulse is read again only while its island sleeps (ENGINE-ISLANDS-SLEEP), and is
    // asserted by IslandSleepTests' sensor and wake rows. Not observed by a Run on an awake island: an exact row's warm state there is
    // only the exact solve's starting working set and bound side
    // (SubstepPasses.cs:458-460, IslandKernel.cs:207-211), not an impulse. A converged solve returns the unique minimiser of its strictly
    // convex face problem from any starting set (ExactRowSolver.cs:962-1003), and the stop rule restarts cold, λ = 0 and v = v*
    // (:1455-1458), so a wrong or missing Keep could change a result only by moving a solve across its work cap (:1231) or into a stall,
    // which no Run stages. Kept built by the owner's ruling of 17 December 2026 ("Keep the built test").
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTableKeepsACommittedTicksWarmValuesAndRollsBackADiscardedOnes(bool commit)
    {
        var table = new RowTable();
        Substep(table, true, 1);
        table.Keep();
        Substep(table, false, 1);
        if (commit) table.Keep(); else table.Discard();
        Assert.Equal([commit ? BoxSide.Upper : BoxSide.Lower], Substep(table, false, 1));
    }

    // T4. Row 1, kept at its lower bound, leaves in a candidate tick while row 2 joins and ends at its upper bound. Discarded, row 1
    // returns with its own lower side, and beside it row 2 starts cold. Control: committed, row 1 is gone, so it returns cold and row 2
    // has its own upper side. Failure excluded: a slot given to a newcomer before its tick is committed, so that a retry finds another
    // row's values there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARowThatLeftInADiscardedTickReturnsWithItsOwnWarmValues(bool commit)
    {
        var table = new RowTable();
        Substep(table, true, 1);
        table.Keep();
        Assert.Equal([null], Substep(table, false, 2));
        if (commit) table.Keep(); else table.Discard();
        Assert.Equal(commit ? [null, BoxSide.Upper] : [BoxSide.Lower, null], Substep(table, false, 1, 2));
    }

    // T4. In each of 100 ticks the only row leaves and a new one joins, every tick first computed once and thrown away. The table needs
    // no more slots at the end than after the first such tick, since a slot serves again once its row's leaving is committed. Failure
    // excluded: a table that grows for as long as a machine makes and breaks contacts.
    [Fact]
    public void SlotsServeAgainOnceTheirRowsLeavingIsCommitted()
    {
        var table = new RowTable();
        var first = 0;
        for (var tick = 1u; tick <= 101; tick++)
        {
            Substep(table, false, tick);
            table.Discard();
            Substep(table, false, tick);
            table.Keep();
            if (tick == 2) first = table.SlotCount;
        }
        Assert.Equal(first, table.SlotCount);
        Assert.Equal(1, table.RowCount);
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
    // epics :4652): a discarded candidate's does not reach its retry and a committed tick's does. The
    // capture-cart rig, its cart the nozzle, so each substep's pair recoils the cart along −x by the blade impulse over 1 kg.
    // Prediction (catalogue-free literals of the rig): R₀ = 2 N (the source's force, under its 20 W ÷ 5 m/s), Ω = 2 rad/s/N × 2 N =
    // 4 rad/s, the branch still pushing at p_max (slip 5 − 0.5 × 4 = 3 m/s), b = 0.5 × 2 ÷ 4 = 0.25 N·m·s; the rotor at rest, the row
    // drives at its bound b·Ω·h = 1 N·m × h and L8 records the blade impulse 1 N·m × h ÷ 0.5 m/rad = 2 N × h = 4.17 × 10⁻³ N·s, the
    // same in every substep of the first two ticks (the 1000 kg·m² rotor reaches 2 × 10⁻⁵ rad/s; the receding cart, under 0.03 m/s,
    // lowers the demand under 1 %), and the pair's work, under 0.2 mJ, stays inside the row's unspent share, about 8 mJ, so it is never
    // scaled. A Run's first substep has no record, so tick 1 recoils the cart by three pairs, 1.25 × 10⁻² m/s, and tick 2 by four,
    // 1.67 × 10⁻² m/s. Each phase compares a retry with a fresh Run of the same ticks within the Untouched Motion bound:
    // - Discard: the reused transport stages tick 1 and discards it (control: the candidate's cart recoiled by more than 6 × 10⁻³ m/s,
    //   three substeps each over twice the bound; predicted 1.25 × 10⁻² m/s), then stages and commits tick 1. Failure: a Discard that
    //   keeps the candidate's last blade impulse applies it in the retry's first substep, which has none, and the retried cart recoils
    //   4.17 × 10⁻³ m/s more than the fresh Run's.
    // - Keep: it then stages tick 2, discards it and stages and commits tick 2 (control: the fresh Run's tick 2 recoiled the cart by
    //   more than its tick 1 did, by over 2 × 10⁻³ m/s, so a committed tick's first substep carries the previous tick's last blade
    //   impulse; predicted 4.17 × 10⁻³ m/s). Failure: a no-op Keep leaves no kept record, so the discard restores none and the retry's
    //   first substep applies no pair, the cart recoiling 4.17 × 10⁻³ m/s less than the fresh Run's.
    // Each failure is over four times the 10⁻³ m/s bound. The rotor is held to its bound too (its spin gains nothing from the pair, whose
    // moment about the hinge reacts into the base). Run in forward and reverse declaration order (epics :4651).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACaptureReactionLeavesNoDiscardedTickAndKeepsACommittedOne(bool reversed)
    {
        const string discardDefect = "defect: a Discard that keeps the candidate's last blade impulse recoils the retried cart " +
            "4.17E-003 m/s more; correct: the fresh Run's";
        const string keepDefect = "defect: a no-op Keep leaves the retry's first substep without the committed tick's blade impulse, " +
            "the cart recoiling 4.17E-003 m/s less; correct: the fresh Run's";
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
    }
}
