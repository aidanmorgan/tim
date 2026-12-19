using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL (epics.md, story ENGINE-ROW-KERNEL, kernel postconditions; Physics Core §5.5 kernel contract) through
/// the solver kernel test interface: <c>Solve(view, pass)</c> on views built as the view type, and on views captured from a Run
/// (<see cref="WorkshopPhysicsEngine.RowAssembled"/>, <see cref="RowCapture.From"/>). Each built body is a free 1 kg body with unit
/// principal moments unless a case says otherwise; h = 1/480 s.</summary>
public sealed class KernelPostconditionTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;

    /// <summary>One substep of the passes on a captured view: Push, then Relax and the later passes; the committed velocities are left in
    /// the view's body table.</summary>
    private static void Solve(SubstepPasses passes, RowCapture capture)
    {
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(capture.Table, capture.Bodies, Step, diagnostics);
        passes.Finish(capture.Table, capture.Bodies, Step, diagnostics, new LedgerPayers());
    }

    /// <summary>J·v of table row <paramref name="r"/> at the body table's velocities (a static body has no entry).</summary>
    private static float RowVelocity(RowCapture capture, int r)
    {
        var (table, bodies) = (capture.Table, capture.Bodies);
        var s = 0f;
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
        {
            var b = bodies.IndexOf(table.EntryBody[e]);
            s += Vector3.Dot(table.EntryTranslation[e], bodies.Velocity[b]) + Vector3.Dot(table.EntryAngular[e], bodies.Spin[b]);
        }
        return s;
    }

    // :4637, the Normal Velocity Residual after Relax (Physics Core §7; ε_v = 1e-4 m/s, Solver Annex). The edge-landing box of
    // RestitutionRunTests: a 1 kg cube of side 0.2 m turned 45° about a horizontal axis parallel to one edge, dropped with that edge 0.5 m
    // above a static plane (pair e = 0.5, bounce threshold 0.5 m/s, μ = 0.5). Every substep of its 2 s Run is captured and, from its
    // landing substep, the first holding a contact normal row, replayed in order through one set of passes, each replayed committed velocity
    // checked against the Run's (guard). The Relax output of a substep is read on a test-only interface (no Run commits the Relax velocity
    // of a substep whose contacts bounce): its contact's history, from the cold substep that followed a substep with no rows (no warm state
    // reaches it), replayed through fresh passes, then that substep replayed on a copy of its view whose contact normal rows declare
    // restitution 0, so that no row bounces and the committed velocity is Relax's (Relax reads no restitution). The landing substep holds
    // only speculative rows (the box arrives at 6.5 mm per substep and bounces on them), so the case reads every substep holding a contact
    // normal row from the landing on, until 48 substeps holding touching rows have been read (0.1 s of resting or rocking contact). After
    // Relax every touching contact row (s ≤ 0, s = gap + s_slop, s_slop = 0.2 mm, §5.5) has J·v ≥ −ε_v and every speculative row
    // J·v ≥ −s/h − ε_v (failure excluded: a box sinking into the floor; a Relax that left its landing contacts approaching would leave J·v
    // near the 3.1 m/s it lands at, against ε_v). Both declaration orders.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterRelaxNoContactRowOfTheEdgeLandingBoxIsLeftApproaching(bool boxFirst)
    {
        const float half = .1f, epsilon = 1e-4f, slop = 2e-4f, replayRounding = 1e-5f;
        const int touchingSubsteps = 48;
        var scene = new LawScene(bench: false);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
        void Box() => scene.Box(new(0f, .5f + half * MathF.Sqrt(2f), 0f), new(half), 1f, new LawMaterial(.5f, .5f, .5f, 0f), turn);
        void Plane() => scene.StaticBox(new(0f, -.5f, 0f), new(2f, .5f, 2f), material: new LawMaterial(1f, .5f, .5f, 0f));
        if (boxFirst) { Box(); Plane(); } else { Plane(); Box(); }
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var captures = new List<RowCapture>();
        engine.RowAssembled = (_, table, bodies) => captures.Add(RowCapture.From(engine, table, bodies));
        world.Step(2 * world.TicksPerSecond, engine: engine);
        static bool IsNormal(RowCapture c, int r) => c.Table.Key[r].Family == RowFamily.ContactNormal;
        var landing = captures.FindIndex(c => Enumerable.Range(0, c.Table.Count).Any(r => IsNormal(c, r)));
        Assert.True(landing > 0, "guard: the box never landed");
        var run = new SubstepPasses();
        int touching = 0, speculative = 0, touchingRead = 0, cold = landing;
        float worstTouching = float.PositiveInfinity, worstSpeculative = float.PositiveInfinity, worstReplay = 0f;
        for (var s = landing; s + 1 < captures.Count && touchingRead < touchingSubsteps; s++)
        {
            var replay = captures[s].CopyTables();
            Solve(run, replay);
            var committed = captures[s + 1].Bodies.Velocity[0] - new Vector3(0f, LawScene.Gravity * Step, 0f);
            worstReplay = MathF.Max(worstReplay, Vector3.Distance(replay.Bodies.Velocity[0], committed));
            if (captures[s - 1].Table.Count == 0) cold = s;
            if (!Enumerable.Range(0, captures[s].Table.Count).Any(r => IsNormal(captures[s], r))) continue;
            var relax = new SubstepPasses();
            for (var j = cold; j < s; j++) Solve(relax, captures[j].CopyTables());
            var view = captures[s].CopyTables();
            for (var r = 0; r < view.Table.Count; r++) if (IsNormal(view, r)) view.Table.Restitution[r] = 0f;
            Solve(relax, view);
            var anyTouching = false;
            for (var r = 0; r < view.Table.Count; r++)
            {
                if (!IsNormal(view, r)) continue;
                var jv = RowVelocity(view, r);
                var separation = view.Table.Error[r] + slop;
                if (separation <= 0f) { touching++; anyTouching = true; worstTouching = MathF.Min(worstTouching, jv); }
                else { speculative++; worstSpeculative = MathF.Min(worstSpeculative, jv + separation / Step); }
            }
            if (anyTouching) touchingRead++;
        }
        output.WriteLine($"edge-landing box (box first {boxFirst}): landing substep {landing}; worst replayed committed velocity difference " +
            $"{worstReplay:E3} m/s; {touchingRead} substeps with touching rows read; {touching} touching rows, least J·v {worstTouching:E3} m/s; " +
            $"{speculative} speculative rows, least J·v + s/h {worstSpeculative:E3} m/s");
        Assert.True(worstReplay <= replayRounding, $"guard: a replayed committed velocity differs from the Run's by {worstReplay:E3} m/s");
        Assert.True(touching > 0 && speculative > 0, $"guard: {touching} touching and {speculative} speculative rows were checked");
        Assert.True(worstTouching >= -epsilon, $"a touching contact row is left approaching at {worstTouching:E3} m/s after Relax");
        Assert.True(worstSpeculative >= -epsilon, $"a speculative contact row closes {worstSpeculative:E3} m/s faster than s/h after Relax");
    }

    private static RowView FreeBodies(int count, params Vector3[] velocities)
    {
        var view = new RowView { Step = Step };
        view.Begin(count, 4);
        for (var b = 0; b < count; b++)
            view.SetBody(b, (uint)(b + 1), 1f, Quaternion.Identity, Vector3.One, b < velocities.Length ? velocities[b] : Vector3.Zero,
                Vector3.Zero);
        return view;
    }

    /// <summary>A rigid box row along +x on body 0 toward <paramref name="target"/> with bound ±<paramref name="limit"/>.</summary>
    private static int BoxRow(RowView view, float target, float limit)
    {
        var r = view.AddRow(RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax, target);
        view.AddEntry(0, Vector3.UnitX, Vector3.Zero);
        view.Lower[r] = -limit; view.Upper[r] = limit;
        return r;
    }

    // Postcondition 2 (failure: a non-finite pass kicking a body or leaving warm state). A non-finite start velocity discards the pass:
    // no velocity changes and every admitted row reports Discarded. Control: the same view with a finite velocity solves its row.
    [Theory]
    [InlineData(float.NaN, true)]
    [InlineData(float.PositiveInfinity, true)]
    [InlineData(0f, false)]
    public void ANonFiniteInputDiscardsThePassAndChangesNoVelocity(float velocity, bool discarded)
    {
        var view = FreeBodies(1, new Vector3(velocity, 0f, 0f));
        var row = BoxRow(view, 1f, 10f);
        // Warm from the previous substep at its upper bound: a discarded pass commits no warm state, so the row starts cold next.
        view.WarmSide[row] = BoxSide.Upper;
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.Equal(discarded, result.Discarded);
        Assert.Equal(discarded ? RowStatus.Discarded : RowStatus.Active, result.Status[row]);
        if (!discarded) return;
        Assert.Equal(Vector3.Zero, result.DeltaVelocity[0]);
        Assert.Equal((false, BoxSide.Free), (result.FinalActive[row], result.FinalSide[row]));
    }
}
