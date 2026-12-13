using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The solver diagnostics read (story ENGINE-ROW-KERNEL, solver diagnostics read), recorded around real L6 solves of views
/// captured from a Run through the solver kernel test interface. The step scheduler's passes (<see cref="SubstepPasses"/>) record every
/// L6 call; here the test opens the tick and substep as the scheduler does and adds L3's counters from the capture. The compared
/// counters of the committed fixtures R2 and R5 are read from the Run's own engine.</summary>
public sealed class RowKernelDiagnosticsTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;

    /// <summary>R1 8 × 8 after settling: 64 islands of one box each, so one substep is 64 Push and 64 Relax calls, each over 7 rows (four
    /// normal rows and a three-row friction patch) and one body; 128 bodies solved; no PostBounce or Kick call (no bounce, no release).
    /// L3 produced 64 contacts, one touching pair per box (the boxes stand 5 cm apart, so none touches another), out of at least as many
    /// candidate pairs. No set is redundant, so both residuals are 0.</summary>
    [Fact]
    public async Task OneSubstepOfTheRestingGridRecordsItsCallsCountsAndContacts()
    {
        await using var run = await FixtureRun.Admit(RowKernelPerformanceFixtures.RestingGrid(8));
        for (var tick = 0; tick < 60; tick++) await run.Advance();
        var capture = run.Capture();
        var diagnostics = Record(capture.Table, capture.Bodies, (capture.CandidatePairs, capture.ContactsProduced));

        Assert.Equal(1, diagnostics.Substeps);
        Assert.Equal((64, 64, 0, 0), (diagnostics.Calls(0, SolverPass.Push), diagnostics.Calls(0, SolverPass.Relax),
            diagnostics.Calls(0, SolverPass.PostBounce), diagnostics.Calls(0, SolverPass.Kick)));
        foreach (var solve in diagnostics.Solves) Assert.Equal((0, 7, 1), (solve.Substep, solve.Rows, solve.Bodies));
        Assert.Equal(128, diagnostics.BodiesSolved(0));
        Assert.Equal(64, diagnostics.ContactsProduced);
        Assert.True(diagnostics.CandidatePairs >= diagnostics.ContactsProduced, $"{diagnostics.CandidatePairs} candidate pairs");
        Assert.Equal((0f, 0f), (diagnostics.ResidualMetres, diagnostics.ResidualRadians));
        var stops = 0; var stalls = 0;
        foreach (var solve in diagnostics.Solves) { stops += solve.WorkCapStops; stalls += solve.Stalls; }
        Assert.Equal((stops, stalls), (diagnostics.WorkCapStops(0), diagnostics.Stalls(0)));
    }

    /// <summary>Steps <paramref name="fixture"/> through the production engine (<see cref="LawWorld.Step"/>, every drive's route closed)
    /// for <paramref name="ticks"/> ticks, handing each tick's solver diagnostics read to <paramref name="observe"/>.</summary>
    private static LawState Run(FixtureScene fixture, int ticks, Action<int, SolverDiagnostics, LawState> observe)
    {
        var world = new LawWorld(fixture.Physics, PhysicsGpuAbi.Admission(fixture.Physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        var engine = new WorkshopPhysicsEngine();
        return world.Step(ticks, (tick, state) => observe(tick, engine.RowDiagnostics, state), supplied: true, engine: engine);
    }

    /// <summary>R5's compared counter (epics :4681–:4682, the compared counters; failure excluded: a drive or an airflow load adding
    /// solves per substep, as a trial replay would): over the fixture's 600 measured ticks after its 2 s settle, the mean bodies solved
    /// per substep (each solve's body count summed over the substep's passes) is at most the replaced engine's 12.574 (its measured
    /// before-value, run log of spec-engine-row-kernel: 50.2950 per tick, three trial solves per substep from the continuous airflow
    /// trial). Preconditions, so the counter is read on the loaded scene the definition names: the rotor turns at its grant-limited
    /// bound against the damper, 1 N·m ÷ 0.2 N·m·s/rad = 5 rad/s (4.91 rad/s at the end of the settle; within 10 %, where an unpowered
    /// drive leaves it at 0), and the airflow pushes the plate off its hanging pose along the jet (its centre more than 1 cm downstream of
    /// x = 3 m; a 2 N jet on the 1 kg plate holds it about 5 cm out, an unpowered jet leaves it hanging at 3 m).</summary>
    [Fact]
    public void R5sBodiesSolvedPerSubstepStayWithinTheReplacedEngines()
    {
        var fixture = RowKernelPerformanceFixtures.DriveAndAirflow();
        long bodies = 0, substeps = 0;
        var final = Run(fixture, RowKernelPerformanceFixtures.SettleTicks + RowKernelPerformanceFixtures.MeasuredTicks, (tick, diagnostics, _) =>
        {
            if (tick <= RowKernelPerformanceFixtures.SettleTicks) return;
            for (var s = 0; s < diagnostics.Substeps; s++, substeps++) bodies += diagnostics.BodiesSolved(s);
        });
        var (rotor, plate) = (final[fixture.Bodies[0]], final[fixture.Bodies[1]]);
        var mean = (double)bodies / substeps;
        output.WriteLine($"R5: {mean:F4} bodies solved per substep over {substeps} substeps; rotor {rotor.Angular.Length():F3} rad/s, " +
            $"plate centre x {plate.Position.X:F4} m");
        Assert.InRange(rotor.Angular.Length(), 4.5f, 5.5f);
        Assert.True(plate.Position.X > 3.01f, $"precondition: the jet holds the plate at x = {plate.Position.X:F4} m");
        Assert.True(mean <= 12.574, $"R5 solves {mean:F4} bodies per substep, above the replaced engine's 12.574");
    }

    /// <summary>R2's compared counter (epics :4680–:4682; failure excluded: candidate pairs growing while contacts do not): L3's
    /// candidate pairs per contact produced, the mean candidate pairs per tick over the mean contacts produced (touching collider pairs)
    /// per tick, is at most the replaced engine's 50.1585 on its own pile (run log of spec-engine-row-kernel: 79,077.27 pairs and
    /// 1,576.55 contacts per tick). Both are read over the same window, the story's: the fixture settles for its 2 s, then the ratio is
    /// taken over all 600 measured ticks, as the before-value was (stage 0, run log E13), so a pile that shifts later in the window,
    /// as this one does (a body reaching about 1 m/s), is compared with the replaced engine over the same stretch. The 840 ticks of the
    /// 256-body pile run for a few minutes, the price of comparing like with like (coordinator ruling 6 of 13 December 2026, run log E46).</summary>
    [Fact]
    public void R2sCandidatePairsPerContactStayWithinTheReplacedEngines()
    {
        const int measured = RowKernelPerformanceFixtures.MeasuredTicks;
        var fixture = RowKernelPerformanceFixtures.MixedPile();
        long pairs = 0, contacts = 0;
        Run(fixture, RowKernelPerformanceFixtures.SettleTicks + measured, (tick, diagnostics, _) =>
        {
            if (tick <= RowKernelPerformanceFixtures.SettleTicks) return;
            pairs += diagnostics.CandidatePairs;
            contacts += diagnostics.ContactsProduced;
        });
        var ratio = (double)pairs / contacts;
        output.WriteLine($"R2: {pairs / (double)measured:F2} candidate pairs and {contacts / (double)measured:F2} contacts per tick over " +
            $"{measured} ticks, ratio {ratio:F4}");
        Assert.True(ratio <= 50.1585, $"R2 makes {ratio:F4} candidate pairs per contact, above the replaced engine's 50.1585");
    }

    private static SolverDiagnostics Record(RowTable table, RowBodyTable bodies, (int CandidatePairs, int ContactsProduced) pairs)
    {
        var diagnostics = new SolverDiagnostics();
        var passes = new SubstepPasses();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        diagnostics.RecordPairs(pairs.CandidatePairs, pairs.ContactsProduced);
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        diagnostics.EndTick();
        return diagnostics;
    }

    /// <summary>Shortfalls are kept per row and substep, and a redundant set's residual is the tick's largest: two conflicting welds
    /// (the redundant-row fit's rig) report 0.003 m, the larger of their errors.</summary>
    [Fact]
    public void ShortfallsAndTheLargestRedundantResidualAreRecorded()
    {
        var view = new RowView { Step = Step };
        view.Begin(1, 2);
        view.SetBody(0, 1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        foreach (var (target, scale, error) in new[] { (.04f, 1f, -.003f), (.12f, 2f, .001f) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push, target);
            view.AddEntry(0, scale * Vector3.UnitX, Vector3.Zero);
            view.Error[row] = error; view.PushCap[row] = RowAssembly.PushSpeed;
        }
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        diagnostics.BeginSubstep();
        diagnostics.RecordSolve(SolverPass.Push, view, new IslandKernel().Solve(view, SolverPass.Push));
        var key = new RowWarmKey(RowSourceTable.Drives, 3, 0, 0, 0);
        diagnostics.RecordShortfall(key, .3f);
        diagnostics.EndTick();

        Assert.Equal(2, diagnostics.Substeps);
        Assert.Equal(.003f, diagnostics.ResidualMetres);
        Assert.Equal(new ShortfallRecord(1, key, .3f), Assert.Single(diagnostics.Shortfalls.ToArray()));
    }

    /// <summary>The tick's managed allocation is measured on the recording thread: a 1 MiB array allocated inside the tick is counted
    /// (positive control), and once its columns have grown the recorder itself allocates nothing over a tick of 200 records.</summary>
    [Fact]
    public void TheTicksManagedAllocationIsMeasuredAndRecordingAllocatesNothing()
    {
        var view = new RowView();
        view.Begin(1, 0);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var diagnostics = new SolverDiagnostics();
        void Tick(bool allocate)
        {
            diagnostics.BeginTick();
            diagnostics.BeginSubstep();
            for (var i = 0; i < 200; i++) diagnostics.RecordSolve(SolverPass.Relax, view, result);
            diagnostics.RecordPairs(5, 2);
            if (allocate) GC.KeepAlive(new byte[1 << 20]);
            diagnostics.EndTick();
        }
        Tick(false);
        Tick(false);
        Assert.Equal(0, diagnostics.AllocatedBytes);
        Tick(true);
        Assert.True(diagnostics.AllocatedBytes >= 1 << 20, $"{diagnostics.AllocatedBytes} bytes");
    }

    /// <summary>Recording needs an open tick and substep: a solve recorded before either is a typed refusal, not a silent count.</summary>
    [Fact]
    public void RecordingOutsideAnOpenSubstepIsRefused()
    {
        var view = new RowView();
        view.Begin(0, 0);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var diagnostics = new SolverDiagnostics();
        Assert.Throws<InvalidOperationException>(() => diagnostics.RecordSolve(SolverPass.Relax, view, result));
        diagnostics.BeginTick();
        Assert.Throws<InvalidOperationException>(() => diagnostics.RecordSolve(SolverPass.Relax, view, result));
    }
}
