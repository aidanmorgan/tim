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

    // Postcondition 1 (failure: a drive pushing harder than its declared effort). A box row asking a 1 kg body for 10 m/s within
    // ±0.5 N·s stops at its upper bound: λ = 0.5 N·s exactly and the body moves 0.5 m/s. Control: within ±20 N·s it reaches its
    // target, λ = 10 N·s below the bound.
    [Theory]
    [InlineData(.5f, .5f, true)]
    [InlineData(20f, 10f, false)]
    public void ABoxRowsImpulseStaysWithinItsBound(float limit, float expected, bool atBound)
    {
        var view = FreeBodies(1);
        var row = BoxRow(view, 10f, limit);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.Equal(atBound ? RowStatus.AtUpperBound : RowStatus.Active, result.Status[row]);
        Assert.True(result.Lambda[row] <= limit, $"λ {result.Lambda[row]} exceeds its bound {limit}");
        Assert.Equal(expected, result.Lambda[row], expected * 1e-5f);
        Assert.Equal(expected, result.DeltaVelocity[0].X, expected * 1e-5f);
    }

    // Postcondition 3 (failure: a solve disturbing a body none of its rows touches). Body 1 has no row and keeps its velocity
    // exactly; a row whose pass mask does not hold the pass leaves its body untouched too.
    [Fact]
    public void ABodyNoRowOfThePassTouchesIsUntouched()
    {
        var view = FreeBodies(2, Vector3.Zero, new Vector3(1f, 2f, 3f));
        BoxRow(view, 1f, 10f);
        var pushOnly = view.AddRow(RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Push, 5f);
        view.AddEntry(1, Vector3.UnitY, Vector3.Zero);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.Equal(Vector3.Zero, result.DeltaVelocity[1]);
        Assert.Equal(Vector3.Zero, result.DeltaSpin[1]);
        Assert.Equal(RowStatus.Inactive, result.Status[pushOnly]);
        Assert.Equal(1f, result.DeltaVelocity[0].X, 1e-5f);
    }

    // A unilateral row (a contact) pulls nothing: a body separating at 1 m/s from a {0, +∞} row of target 0 keeps its speed and the row
    // is inactive with λ = 0; approaching at 1 m/s it is stopped with λ = 1 N·s (failure: a contact that sticks or lets a body through).
    [Theory]
    [InlineData(1f, 0f, 1f, false)]
    [InlineData(-1f, 1f, 0f, true)]
    public void AUnilateralRowOnlyPushes(float approach, float impulse, float after, bool active)
    {
        var view = FreeBodies(1, new Vector3(0f, approach, 0f));
        var row = view.AddRow(RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax, 0f);
        view.AddEntry(0, Vector3.UnitY, Vector3.Zero);
        view.Lower[row] = 0f;
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.Equal(active ? RowStatus.Active : RowStatus.Inactive, result.Status[row]);
        Assert.Equal(impulse, result.Lambda[row], 1e-5f);
        Assert.Equal(after, approach + result.DeltaVelocity[0].Y, 1e-5f);
    }

    // Postcondition 4 (failure: an outcome depending on traversal or declaration order). The canonical row order sorts by co-solve
    // key element by element, a key that is a prefix of another first ({1} before {1, 2} before {2}); then by family (a contact normal
    // before a joint lock whatever their tables); then by table (Joints before contact pairs within one family); then by source, pair,
    // row index and feature. The same rows added in two insertion orders sort to the same sequence of keys.
    [Fact]
    public void TheCanonicalRowOrderIsIndependentOfInsertionOrder()
    {
        (uint[] Bodies, RowOrderKey Key)[] rows =
        [
            ([2], new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 9, 0, 0, 0)),
            ([1, 2], new(RowFamily.JointLock, RowSourceTable.Joints, 4, 0, 1, 0)),
            ([1, 2], new(RowFamily.JointLock, RowSourceTable.Joints, 4, 0, 0, 0)),
            ([1, 2], new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 7, 0, 0, 3)),
            ([1], new(RowFamily.JointLock, RowSourceTable.Joints, 5, 0, 0, 0)),
            ([1], new(RowFamily.JointLock, RowSourceTable.ContactPairs, 1, 0, 0, 0)),
            ([1, 2], new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 7, 0, 0, 1)),
        ];
        RowOrderKey[] Sorted(IEnumerable<int> insertion)
        {
            var table = new RowTable();
            foreach (var i in insertion)
            {
                table.Add(rows[i].Key, default, RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax);
                foreach (var body in rows[i].Bodies) table.AddEntry(body, Vector3.UnitX, Vector3.Zero);
            }
            table.Sort();
            return [.. table.Order.AsSpan(0, table.Count).ToArray().Select(r => table.Key[r])];
        }
        var forward = Sorted(Enumerable.Range(0, rows.Length));
        Assert.Equal(forward, Sorted(Enumerable.Range(0, rows.Length).Reverse()));
        Assert.Equal([rows[4].Key, rows[5].Key, rows[6].Key, rows[3].Key, rows[2].Key, rows[1].Key, rows[0].Key], forward);
    }
}
