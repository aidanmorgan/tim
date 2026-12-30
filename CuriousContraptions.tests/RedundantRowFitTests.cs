using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The Solver Annex's redundant-row rule: a dependent equality set whose targets conflict takes the least-squares fit of all
/// its targets, weighted by 1/K_rr, scaled as a whole into its rows' push caps in Push, and the kernel reports the set's largest
/// position error over its linear rows in metres and its angular rows in radians (the solver diagnostics interface's output). Read in
/// Runs of conflicting joints, of a lock that conflicts with contacts and of a coupling that moves nothing, on a free 1 kg box of side
/// 0.2 m; the whole-fit scale in Push is read in a Run of conflicting joints at unequal radii. The 1/K_rr weighting and the scale's
/// absence in Relax are read on built views, owner-delegated exceptions no Run reaches.</summary>
public sealed class RedundantRowFitTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    /// <summary>Physics Core §7 Joint Rest Error: a joint at rest within 0.5 mm.</summary>
    private const float JointRestError = .0005f;
    /// <summary>The box's farthest point from its centre, √3 × 0.1 m: Joint Rest Error read as an arc there bounds an axis error.</summary>
    private const float Corner = .1732f;
    /// <summary>§7 Push-Out Speed, v_push = 0.15 m/s; the at-rest thresholds 0.01 m/s and 0.02 rad/s.</summary>
    private const float PushOutSpeed = .15f, RestSpeed = .01f, RestSpin = .02f;
    /// <summary>The Untouched Motion bound: a body no impulse acts on changes speed by at most 10⁻³ m/s in a tick.</summary>
    private const float Untouched = 1e-3f;

    private record struct Conflict(LawBody Box, Vector3 SecondAnchor, Vector3 SecondAxis, float ResidualMetres, float ResidualRadians,
        float FastestStep, float FastestSpeed, float FastestSpin);

    /// <summary>The box (no gravity, at rest at (0, 2, 0)) held by two continuous revolutes about z at its centre, to two static
    /// anchors: the first at the box's centre with its axis along z, the second <paramref name="offset"/> along x with its axis turned
    /// <paramref name="angle"/> about x. Steps 1 s and returns the final box, the second anchor's point and axis, the last tick's
    /// reported residuals of a tick on which the box was awake (once the fit settles its island sleeps, §5.3, and an asleep island is
    /// not solved, so reports no residual; ENGINE-ISLANDS-SLEEP run log E3), and the largest per-tick displacement, speed and
    /// spin.</summary>
    private static Conflict Conflicting(float offset, float angle, bool reversed)
    {
        var scene = new LawScene(bench: false);
        var first = scene.StaticBox(new(0f, 2f, 0f), new(.01f));
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
        var second = scene.StaticBox(new(offset, 2f, 0f), new(.01f), turn);
        scene.DisableCollision(scene.ColliderOf(first));
        scene.DisableCollision(scene.ColliderOf(second));
        var box = scene.Box(new(0f, 2f, 0f), new(.1f), 1f, new LawMaterial(0f, .1f, .5f, 0f), gravity: 0f);
        LawScene.InOrder(reversed,
            () => scene.Revolute(first, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous),
            () => scene.Revolute(second, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous));
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var last = world.Initial(box).Position;
        float metres = 0f, radians = 0f, step = 0f, speed = 0f, spin = 0f;
        var end = world.Step(world.TicksPerSecond, (_, state) =>
        {
            var body = state[box];
            step = MathF.Max(step, Vector3.Distance(body.Position, last));
            last = body.Position;
            speed = MathF.Max(speed, (float)body.Speed);
            spin = MathF.Max(spin, (float)body.Spin);
            if (!state.Asleep(box))
                (metres, radians) = (engine.RowDiagnostics.ResidualMetres, engine.RowDiagnostics.ResidualRadians);
        }, prepare: run => engine = run)[box];
        return new(end, new(offset, 2f, 0f), Vector3.Transform(Vector3.UnitZ, turn), metres, radians, step, speed, spin);
    }

    private static float Between(Vector3 a, Vector3 b) => MathF.Asin(MathF.Min(1f, Vector3.Cross(a, b).Length()));

    // Two conflicting joints meet midway (failure excluded: the rank rule keeping the first joint's target and dropping the second, so
    // the box stays on one anchor's joint with the whole conflict on the other, or the order of declaration choosing which). Linear: the
    // second anchor 3 mm along x; angular: its axis turned 6 mrad about x. Each is small enough that neither row's correction reaches its
    // push cap, so the fit stands: after 1 s the box sits midway, its two joint errors equal within a quarter of the conflict, 0.75 mm or
    // 1.5 mrad (a first-joint-kept box has errors 0 and the whole conflict). The reported residual, the solver diagnostics interface's
    // output for the set, is the larger joint error in its own measure within a quarter of the conflict; the larger error is half the
    // conflict, so a residual not reported misses by half the conflict, and one reported under the other measure leaves its own measure
    // at 0 and misses by half the conflict there. The fit moves only positions: the box stays at rest (under 0.01 m/s and 0.02 rad/s) at
    // every tick. Control: consistent anchors leave both joints within Joint Rest Error and report no residual beyond it.
    [Theory]
    [InlineData(.003f, 0f, false)]
    [InlineData(.003f, 0f, true)]
    [InlineData(0f, .006f, false)]
    [InlineData(0f, 0f, false)]
    public void ConflictingJointsMeetMidwayAndReportTheirLargestErrorByMeasure(float offset, float angle, bool reversed)
    {
        var run = Conflicting(offset, angle, reversed);
        var axis = Vector3.Transform(Vector3.UnitZ, run.Box.Rotation);
        var (e1, e2) = (Vector3.Distance(run.Box.Position, new(0f, 2f, 0f)), Vector3.Distance(run.Box.Position, run.SecondAnchor));
        var (a1, a2) = (Between(axis, Vector3.UnitZ), Between(axis, run.SecondAxis));
        output.WriteLine($"conflict {offset * 1000} mm, {angle * 1000} mrad (reversed {reversed}): joint errors {e1 * 1000:F4} / {e2 * 1000:F4} mm, " +
            $"{a1 * 1000:F4} / {a2 * 1000:F4} mrad; residual {run.ResidualMetres * 1000:F4} mm, {run.ResidualRadians * 1000:F4} mrad; " +
            $"fastest {run.FastestSpeed:E3} m/s, {run.FastestSpin:E3} rad/s");
        var linear = offset > 0f ? offset / 4f : JointRestError;
        var angular = angle > 0f ? angle / 4f : JointRestError / Corner;
        Assert.True(run.FastestSpeed < RestSpeed && run.FastestSpin < RestSpin,
            $"the fit moved the box at {run.FastestSpeed:E3} m/s, {run.FastestSpin:E3} rad/s");
        Assert.True(MathF.Abs(e1 - e2) <= linear && MathF.Max(e1, e2) <= offset / 2f + linear,
            $"the joints' errors are {e1 * 1000:F3} and {e2 * 1000:F3} mm across a {offset * 1000} mm conflict");
        Assert.True(MathF.Abs(a1 - a2) <= angular && MathF.Max(a1, a2) <= angle / 2f + angular,
            $"the joints' axis errors are {a1 * 1000:F3} and {a2 * 1000:F3} mrad across a {angle * 1000} mrad conflict");
        Assert.True(MathF.Abs(run.ResidualMetres - MathF.Max(e1, e2)) <= linear,
            $"the diagnostics residual is {run.ResidualMetres * 1000:F3} mm; the larger joint error is {MathF.Max(e1, e2) * 1000:F3} mm");
        Assert.True(MathF.Abs(run.ResidualRadians - MathF.Max(a1, a2)) <= angular,
            $"the diagnostics residual is {run.ResidualRadians * 1000:F3} mrad; the larger axis error is {MathF.Max(a1, a2) * 1000:F3} mrad");
    }

    // Boundary: a conflict past the push cap (Physics Core §7 Push-Out Speed: the cap bounds each row's Push target, not the Push face;
    // failure excluded: a badly authored assembly snapping its part across the conflict, or launching it). The second anchor 20 mm along
    // x. Each row's Push target is capped before the fit, so the box settles short of midway, where the near joint's correction balances
    // the far one's capped correction (1.9 and 18.1 mm on the current kernel, the design's settle; midway is asserted only for the in-cap
    // conflicts above). Each assertion with the defect it catches: at every tick the box moves at most v_push over the tick, 1.25 mm
    // (with both the row caps and the whole-fit scale removed, the fit's Push target is the soft lock's bias toward midway,
    // β × 10 mm ÷ h ≈ 0.8 m/s, and the box moves about 5 mm in its first tick; either cap alone still holds it to 1.25 mm, so the
    // whole-fit scale has its own Run below); the box stays at rest at every tick, under 0.01 m/s and 0.02 rad/s (a Push correction
    // committed as velocity moves it at up to v_push, 0.15 m/s); and the reported residual, the solver diagnostics interface's output, is
    // the larger joint error within Joint Rest Error (a residual not reported, or reported in radians, misses by the 18 mm far error).
    [Fact]
    public void AConflictPastThePushCapMovesNoFasterThanPushOutSpeedAndCommitsNoSpeed()
    {
        var run = Conflicting(.02f, 0f, false);
        var far = MathF.Max(Vector3.Distance(run.Box.Position, new(0f, 2f, 0f)), Vector3.Distance(run.Box.Position, run.SecondAnchor));
        output.WriteLine($"20 mm conflict: largest tick displacement {run.FastestStep * 1000:F4} mm, far joint error {far * 1000:F4} mm, " +
            $"residual {run.ResidualMetres * 1000:F4} mm, fastest {run.FastestSpeed:E3} m/s");
        Assert.True(run.FastestStep <= PushOutSpeed * 4f * Step, $"the fit moved the box {run.FastestStep * 1000:F3} mm in a tick");
        Assert.True(run.FastestSpeed < RestSpeed && run.FastestSpin < RestSpin,
            $"the fit moved the box at {run.FastestSpeed:E3} m/s, {run.FastestSpin:E3} rad/s");
        Assert.True(MathF.Abs(run.ResidualMetres - far) <= JointRestError,
            $"the diagnostics residual is {run.ResidualMetres * 1000:F3} mm; the far joint's error is {far * 1000:F3} mm");
    }

    // A fit whose target passes one of its rows' own caps is scaled as a whole into that cap (Solver Annex, redundant rows; failure
    // excluded: the fit applied unscaled, turning a part faster than its own joints' caps allow). The box is held by two continuous
    // revolutes whose axes conflict by 0.05 rad about x: the near one at the box's centre, its anchor's axis turned, with Joint Rest Error
    // radius the box's corner, √3 × 0.1 = 0.173 m (cap v_push ÷ r = 0.87 rad/s); the far one 1 m along x, at a point of the box frame
    // outside the box, with radius the box's farthest corner from it, √(1.1² + 2 × 0.1²) = 1.109 m (cap 0.135 rad/s). The box starts
    // aligned with the far joint, so the near row's target sits at its cap and the far row's at 0: their fit turns the box at half the
    // near cap, 0.43 rad/s, past the far row's cap, and the whole fit scales to 0.135 rad/s, 1.13 mrad per tick. At every tick the box
    // turns by at most 1.5 times that (unscaled it turns 3.6 mrad per tick, 3.2 times, so half the gap is 2.1 times); it turns by at
    // least half of it in the first tick (failure: the scaled fit dropped and the conflict left standing); and it stays at rest at every
    // tick, under 0.01 m/s and 0.02 rad/s, since Push moves only positions.
    [Fact]
    public void AFitPastItsFarJointsCapTurnsThePartNoFasterThanThatCap()
    {
        const float angle = .05f, farRadius = 1.109f;
        var scene = new LawScene(bench: false);
        var near = scene.StaticBox(new(0f, 2f, 0f), new(.01f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle));
        var far = scene.StaticBox(new(1f, 2f, 0f), new(.01f));
        scene.DisableCollision(scene.ColliderOf(near));
        scene.DisableCollision(scene.ColliderOf(far));
        var box = scene.Box(new(0f, 2f, 0f), new(.1f), 1f, new LawMaterial(0f, .1f, .5f, 0f), gravity: 0f);
        scene.Revolute(near, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.Revolute(far, box, ConstraintFrame.Identity, new(new(1f, 0f, 0f), Quaternion.Identity), -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        var world = scene.Admit();
        var cap = PushOutSpeed / farRadius / world.TicksPerSecond;
        var axis = Vector3.UnitZ;
        float first = 0f, largest = 0f, speed = 0f, spin = 0f;
        world.Step(world.TicksPerSecond, (tick, state) =>
        {
            var body = state[box];
            var now = Vector3.Transform(Vector3.UnitZ, body.Rotation);
            var turn = Between(axis, now);
            axis = now;
            if (tick == 1) first = turn;
            largest = MathF.Max(largest, turn);
            speed = MathF.Max(speed, (float)body.Speed);
            spin = MathF.Max(spin, (float)body.Spin);
        });
        output.WriteLine($"far cap {cap * 1000:F4} mrad per tick: first tick {first * 1000:F4} mrad, largest {largest * 1000:F4} mrad; " +
            $"fastest {speed:E3} m/s, {spin:E3} rad/s");
        Assert.True(largest <= 1.5f * cap, $"the box turned {largest * 1000:F4} mrad in a tick against the far cap's {cap * 1000:F4} mrad");
        Assert.True(first >= .5f * cap, $"the box turned {first * 1000:F4} mrad in the first tick against the far cap's {cap * 1000:F4} mrad");
        Assert.True(speed < RestSpeed && spin < RestSpin, $"the fit moved the box at {speed:E3} m/s, {spin:E3} rad/s");
    }

    // A dependent lock that conflicts with contacts keeps the face's velocity (failure excluded: a sliding body redundantly locked
    // against its supports stopping dead, or moving at a speed no impulse gave it). The box slides along x at 0.5 m/s on a frictionless
    // static floor, held by a prismatic slider along x to a static anchor whose line lies <paramref name="lockOffset"/> below the box's
    // centre. Precondition, for the conflicting case: the box rests between the two heights, at least a tenth of the 1 mm offset from
    // each: below 0.1 m, where its contacts alone hold it, and above the lock's line, so lock and contacts pull against each other all
    // the time (how they share the conflict is not a contract). No row acts along x, so its slide changes by at most the Untouched Motion
    // bound in each tick of 1 s (a lock or contact fighting the slide stops it, 0.5 m/s, or changes it by its impulse). Control: a lock on
    // the box's resting line.
    [Theory]
    [InlineData(-.001f)]
    [InlineData(0f)]
    public void ARedundantLockAgainstContactsKeepsTheSlide(float lockOffset)
    {
        var scene = new LawScene(bench: false);
        var frictionless = new LawMaterial(0f, .1f, 0f, 0f);
        scene.StaticBox(new(0f, -.5f, 0f), new(5f, .5f, 2f), material: frictionless);
        var anchor = scene.StaticBox(new(0f, .1f + lockOffset, 0f), new(.01f));
        scene.DisableCollision(scene.ColliderOf(anchor));
        var box = scene.Box(new(0f, .1f, 0f), new(.1f), 1f, frictionless, velocity: new(.5f, 0f, 0f));
        var alongX = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f));
        scene.Prismatic(anchor, box, alongX, alongX, -3f, 3f, 0f, 0f, ConnectedCollision.Disabled);
        var world = scene.Admit();
        float worstChange = 0f, slide = .5f;
        var rests = world.Step(world.TicksPerSecond, (_, state) =>
        {
            var b = state[box];
            worstChange = MathF.Max(worstChange, MathF.Abs(b.Velocity.X - slide));
            slide = b.Velocity.X;
        })[box].Position.Y;
        output.WriteLine($"lock {lockOffset * 1000} mm: largest per-tick slide change {worstChange:E3} m/s, rests at {rests:F5} m");
        if (lockOffset < 0f)
            Assert.True(rests is > .0991f and < .0999f, $"precondition: lock and contacts no longer conflict (the box rests at {rests:F5} m)");
        Assert.True(worstChange <= Untouched, $"the slide changed by {worstChange:E3} m/s in a tick");
    }

    // A row that moves nothing is left out of the fit, and the rest are still fitted (Solver Annex, redundant rows: a row with K_rr = 0
    // has no fit of its own; failure excluded: the singular row abandoning the whole fit, so the box stays on one joint with the whole
    // conflict on the other). The 3 mm conflicting joints above, with a ratio transmission of 1 between the two
    // hinges: both coordinates are the box's turn about z, so the ratio row's two terms on the box cancel and its summed Jacobian is 0
    // (precondition, a setup read of the assembled rows). After 1 s the box still sits midway, its two joint errors equal within a
    // quarter of the conflict, 0.75 mm (an abandoned fit leaves 0 and 3 mm), the reported residual, the solver diagnostics interface's
    // output, is the larger joint error within the same 0.75 mm (a residual not reported misses by 1.5 mm), and the box stays at rest
    // (under 0.01 m/s and 0.02 rad/s) at every tick. Probed: 1.5000/1.5000 mm, residual 1.5000 mm, speed 0.
    [Fact]
    public void ACouplingThatMovesNothingIsLeftOutOfTheFitAndTheConflictingJointsStillMeetMidway()
    {
        const float offset = .003f;
        var scene = new LawScene(bench: false);
        var first = scene.StaticBox(new(0f, 2f, 0f), new(.01f));
        var second = scene.StaticBox(new(offset, 2f, 0f), new(.01f));
        scene.DisableCollision(scene.ColliderOf(first));
        scene.DisableCollision(scene.ColliderOf(second));
        var box = scene.Box(new(0f, 2f, 0f), new(.1f), 1f, new LawMaterial(0f, .1f, .5f, 0f), gravity: 0f);
        var a = scene.Revolute(first, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        var b = scene.Revolute(second, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.Transmission(new(a), new(b), 1f);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var coupling = float.PositiveInfinity;
        void Hook(WorkshopPhysicsEngine run) => run.RowAssembled = (_, table, _) =>
        {
            foreach (var r in table.Rows)
                if (table.Key[r].Family == RowFamily.RatioRow)
                    coupling = Enumerable.Range(table.EntryStart[r], table.EntryCount[r])
                        .Sum(e => table.EntryAngular[e].Length() + table.EntryTranslation[e].Length());
        };
        float speed = 0f, spin = 0f, residual = 0f;
        var end = world.Step(world.TicksPerSecond, (_, state) =>
        {
            speed = MathF.Max(speed, (float)state[box].Speed);
            spin = MathF.Max(spin, (float)state[box].Spin);
            if (!state.Asleep(box)) residual = engine.RowDiagnostics.ResidualMetres; // an asleep island reports none (Conflicting)
        }, prepare: run => { engine = run; Hook(run); })[box];
        Assert.True(coupling == 0f, $"precondition: the ratio row's summed Jacobian is {coupling:E3}, not 0");
        var (e1, e2) = (Vector3.Distance(end.Position, new(0f, 2f, 0f)), Vector3.Distance(end.Position, new(offset, 2f, 0f)));
        Assert.True(speed < RestSpeed && spin < RestSpin, $"the fit moved the box at {speed:E3} m/s, {spin:E3} rad/s");
        Assert.True(MathF.Abs(e1 - e2) <= offset / 4f, $"the joint errors are {e1 * 1000:F4} and {e2 * 1000:F4} mm");
        Assert.True(MathF.Abs(residual - MathF.Max(e1, e2)) <= offset / 4f,
            $"the diagnostics residual is {residual * 1000:F3} mm; the larger joint error is {MathF.Max(e1, e2) * 1000:F3} mm");
    }

    /// <summary>A built view of a free 1 kg body (unit principal moments) at rest with equality rows on one coordinate along x, each
    /// row's Jacobian that coordinate scaled by its scale, with its target and the 0.15 m/s push cap.</summary>
    private static RowView Welds(params (float Target, float Scale)[] rows)
    {
        var view = new RowView { Step = Step };
        view.Begin(1, rows.Length);
        view.SetBody(0, 1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        foreach (var (target, scale) in rows)
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, target);
            view.AddEntry(0, scale * Vector3.UnitX, Vector3.Zero);
            view.PushCap[row] = RowAssembly.PushSpeed;
        }
        return view;
    }

    // The fit weights each row by 1/K_rr (Solver Annex, redundant rows). Two welds of one coordinate, the second the first scaled by 2
    // (K₂ = 4 K₁), with targets 0.04 and 0.12 m/s: the coordinate moves at the weighted fit (2 × 0.04 + 0.12) ÷ 4 = 0.05 m/s within
    // 0.003 m/s (failure excluded: the fit unweighted, (0.04 + 2 × 0.12) ÷ 5 = 0.056 m/s, the nearest wrong outcome, so 0.003 sits inside
    // half its gap; one row's target alone, 0.04 or 0.06 m/s). Owner-delegated exception (coordinator, 19 December 2026), on a built
    // view: no Run observes the weighting, since every conflicting set the Runs build holds rows of equal K_rr (two joints on one body
    // pair) (deferred-work.md#redundant-fit-whole-scale-reachability). A row that moves nothing is read in a Run,
    // ACouplingThatMovesNothingIsLeftOutOfTheFitAndTheConflictingJointsStillMeetMidway.
    [Fact]
    public void TheFitWeightsEachRowByItsInverseStiffness()
    {
        var result = new IslandKernel().Solve(Welds((.04f, 1f), (.12f, 2f)), SolverPass.Push);
        Assert.False(result.Discarded);
        Assert.Equal(.05f, result.DeltaVelocity[0].X, .003f);
    }

    // The whole-fit scale applies in Push only: in Relax the fit stands unscaled (Solver Annex, redundant rows; failure excluded: Relax's
    // velocities held to v_push, so a fast part's joints could not carry or stop it). Two welds of one coordinate as above, targets 0.14
    // and 0.6 m/s, fit to 0.22 m/s of the coordinate; scaled into the 0.15 m/s cap, as in Push, it would be 0.075 m/s, so 0.07 m/s sits
    // inside half that gap. Owner-delegated exception (coordinator, 19 December 2026), on a built view: no Run reaches a Relax fit past a
    // cap. The only equality rows with a finite push cap are joint locks, whose Relax target is 0 (JointRowAssembly.Lock sets only the
    // Push target), so a Relax fit of them is 0; the Run attempt, a slider falling at 1 m/s onto its stop, is stopped by Relax within a
    // tick, more than v_push, but no other row conflicts with its stop row, so nothing is fitted
    // (deferred-work.md#redundant-fit-whole-scale-reachability).
    [Fact]
    public void AFitPastItsPushCapStandsUnscaledInRelax()
    {
        var result = new IslandKernel().Solve(Welds((.14f, 1f), (.6f, 2f)), SolverPass.Relax);
        Assert.False(result.Discarded);
        Assert.Equal(.22f, result.DeltaVelocity[0].X, .07f);
    }
}
