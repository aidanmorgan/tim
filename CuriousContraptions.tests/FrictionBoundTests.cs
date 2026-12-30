using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The single sweep's friction bound (Physics Core, Solver Annex, method step 3; coordinator ruling 1 of 12 December 2026): a
/// friction patch is projected inside the ball of μ times the normal impulses step 1 gave its normal rows, and step 3 re-solves the
/// normal rows without re-projecting friction, so a committed friction impulse can exceed μ times its committed normal. That excess lasts
/// one substep, the patch's first loaded one, and stays within μ times the step-1 normal; from the next substep on, warm-started, the
/// committed friction is within μ times the committed normal. Read on a Run's own substeps through the solver kernel test interface:
/// every substep's assembled view is captured from the Run (<see cref="WorkshopPhysicsEngine.RowAssembled"/>) and the captured views
/// are replayed in order through one set of passes, whose committed impulses are the Run's (checked against the Run's committed
/// velocities); the step-1 normals of the first loaded substep are that view's Relax with its friction rows withheld, which is step 1
/// alone from the same start, since a first loaded substep has no warm friction. No Run produces that condition: the step-1 normal is
/// an impulse inside the substep's solve, replaced by step 3's re-solve before anything is committed, so it is read only on a captured
/// view with one input replaced (the friction rows' pass mask withheld), through the kernel's own substep interface (SubstepPasses'
/// Push, then Finish). The same replay gives the committed patch impulses the second half reads, which a Run's committed velocities
/// cannot split per patch on the two-rail seat.</summary>
public sealed class FrictionBoundTests
{
    private const float SphereRadius = .05f, RailRadius = .1f, Mu = .5f, Mass = 1f, Step = 1f / 480f;

    /// <summary>The Coulomb share: a friction impulse may reach 1.05 times μ times the normal impulse it is checked against. Failure
    /// excluded: a grip 10 % beyond its Coulomb limit, μ acting as 0.55 for the declared 0.5, which holds a ball on a slope up to
    /// atan 0.55 = 28.8° where it should slip above atan 0.5 = 26.6°; 1.05 is half that gap (the rails' share in
    /// <c>RollingResistanceTests</c>). The measured worst after the first loaded substep is 1.00018.</summary>
    private const float CoulombShare = 1.05f;

    /// <summary>The replay guard (m/s): a replayed committed velocity within 2.5·10⁻⁴ m/s of the Run's. Failure excluded: a replay that
    /// is not the Run's solve (a pass or the warm start missing), which reads impulses the Run never committed and differs by up to one
    /// substep's friction, μ·m·g·h = 0.5 × 1 kg × 9.81 m/s² ÷ 480 = 1.0·10⁻² N·s, 1.0·10⁻² m/s on the 1 kg sphere; the guard must also
    /// resolve the Coulomb check it supports, 5 % of that friction, 5.1·10⁻⁴ m/s, and 2.5·10⁻⁴ m/s is half of it.</summary>
    private const float ReplayAllowance = 2.5e-4f;

    /// <summary>The rails of <c>RollingResistanceTests</c>: a 1 kg sphere of radius 0.05 m rolling at 1 m/s along two static cylinder
    /// rails of radius 0.1 m whose contact normals lie θ from vertical, μ 0.5, admitted touching both at zero depth; one second of its
    /// Run, each substep's view captured, and the Run's committed velocity of each substep. The sphere is the scene's one dynamic body,
    /// so declaration order cannot reach the outcome: the rails are declared first.</summary>
    private static (List<RowCapture> Captures, List<Vector3> Committed) Rails(float degrees)
    {
        var scene = new LawScene(bench: false);
        var along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
        var theta = degrees * MathF.PI / 180f;
        var gap = 2f * (SphereRadius + RailRadius) * MathF.Sin(theta);
        var height = MathF.Sqrt((SphereRadius + RailRadius) * (SphereRadius + RailRadius) - gap * gap / 4f);
        Vector3[] rails = [new(0f, 1f, -gap / 2f), new(0f, 1f, gap / 2f)];
        foreach (var rail in rails) scene.StaticCylinder(rail, RailRadius, 3f, along, new LawMaterial(0f, .1f, Mu, .01f));
        var sphere = scene.Sphere(new(-1.5f, 1f + height, 0f), SphereRadius, Mass, new LawMaterial(0f, .1f, Mu, .03f),
            new(1f, 0f, 0f), new(0f, 0f, -1f / (SphereRadius * MathF.Cos(theta))), 0f, LawScene.Gravity);
        var world = scene.Admit();
        var captures = new List<RowCapture>();
        var end = world.Step(world.TicksPerSecond,
            prepare: engine => engine.RowAssembled = (_, table, bodies) => captures.Add(RowCapture.From(engine, table, bodies)))[sphere].Velocity;
        // The next substep's velocity at its assembly less its gravity (the sphere has no drag), the last the tick's committed velocity.
        var committed = captures.Skip(1).Select(c => c.Bodies.Velocity[0] - new Vector3(0f, LawScene.Gravity * Step, 0f)).Append(end).ToList();
        return (captures, committed);
    }

    /// <summary>Each friction patch's committed tangential impulse |λ_t| and μ times its normal rows' impulses in
    /// <paramref name="normals"/>.</summary>
    private static List<(float Tangent, float Bound)> Patches(RowTable table, float[] impulse, float[] normals)
    {
        var blocks = new SortedDictionary<int, (float Squared, float Bound)>();
        foreach (var r in table.Rows)
        {
            if (table.Key[r].Family != RowFamily.FrictionPatch) continue;
            var normal = 0f;
            for (var i = table.NormalStart[r]; i < table.NormalStart[r] + table.NormalCount[r]; i++)
                normal += table.NormalShare[i] * normals[table.NormalRows[i]];
            blocks.TryGetValue(table.CoulombBlock[r], out var b);
            blocks[table.CoulombBlock[r]] = (b.Squared + impulse[r] * impulse[r], table.Coefficient[r] * normal);
        }
        return blocks.Values.Select(b => (MathF.Sqrt(b.Squared), b.Bound)).ToList();
    }

    /// <summary>One substep of the passes on a captured view: Push, then Relax and the later passes; the committed impulses
    /// by row slot.</summary>
    private static float[] Solve(SubstepPasses passes, RowCapture capture)
    {
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(capture.Table, capture.Bodies, Step, diagnostics);
        passes.Finish(capture.Table, capture.Bodies, Step, diagnostics, new LedgerPayers());
        return passes.Impulse[..capture.Table.SlotCount];
    }

    // Measured (run log E45): on the first loaded substep the committed friction is 1.41 (30°), 0.21 (45°), 7.49 (60°) and 2.71 (75°)
    // times μ times its committed normal and never above μ times its step-1 normal; afterwards at most 1.00018 of μ times its committed
    // normal (the saturated 45° seat, 8.7·10⁻⁷ N·s, within the Coulomb share). Failure excluded: a friction patch gripping beyond what
    // its normal load allows for longer than one substep, or beyond its step-1 load at all, so a ball is held where it should slip.
    //
    // Coordinator exception (coordinator ruling under owner delegation, 19 December 2026): kept on the Run's captured views, replayed
    // through the kernel's own substep interface, because no Run reaches the step-1 normal or a per-patch committed impulse. The step-1
    // normal is an impulse inside the substep's solve, replaced by step 3's re-solve before anything is committed, and the Run's
    // committed velocities cannot split the friction impulse per patch on the two-rail seat
    // (deferred-work.md#kernel-branch-reachability).
    [Theory]
    [InlineData(30f)]
    [InlineData(45f)]
    [InlineData(60f)]
    [InlineData(75f)]
    public void AFrictionPatchExceedsMuTimesItsCommittedNormalOnlyOnItsFirstLoadedSubstepAndNeverItsStepOneNormal(float degrees)
    {
        var (captures, committed) = Rails(degrees);
        var passes = new SubstepPasses();
        var firstLoaded = -1;
        for (var s = 0; s < captures.Count; s++)
        {
            var capture = captures[s];
            var holdsPatch = capture.Table.Rows.ToArray().Any(r => capture.Table.Key[r].Family == RowFamily.FrictionPatch);
            if (firstLoaded < 0 && holdsPatch)
            {
                // Step 1 alone: the same view with its friction rows withheld, solved by passes with no warm friction, as the Run had none.
                var withheld = capture.CopyTables();
                foreach (var r in withheld.Table.Rows)
                    if (withheld.Table.Bound[r] == RowBoundKind.Coulomb) withheld.Table.PassMask[r] = RowPasses.None;
                var stepOne = Solve(new SubstepPasses(), withheld);
                var impulse = Solve(passes, capture);
                Assert.True(Vector3.Distance(capture.Bodies.Velocity[0], committed[s]) <= ReplayAllowance,
                    $"guard: substep {s}'s replayed committed velocity {capture.Bodies.Velocity[0]} is not the Run's {committed[s]}");
                foreach (var (tangent, bound) in Patches(capture.Table, impulse, stepOne))
                    Assert.True(tangent <= CoulombShare * bound,
                        $"substep {s}: |λt| {tangent:E4} N·s exceeds μ times the step-1 normal, {bound:E4} N·s");
                if (Patches(capture.Table, impulse, impulse).Any(p => p.Bound > 0f)) firstLoaded = s;
                continue;
            }
            var committedImpulse = Solve(passes, capture);
            Assert.True(Vector3.Distance(capture.Bodies.Velocity[0], committed[s]) <= ReplayAllowance,
                $"guard: substep {s}'s replayed committed velocity {capture.Bodies.Velocity[0]} is not the Run's {committed[s]}");
            if (firstLoaded < 0) continue;
            foreach (var (tangent, bound) in Patches(capture.Table, committedImpulse, committedImpulse))
                Assert.True(tangent <= CoulombShare * bound,
                    $"substep {s} (first loaded {firstLoaded}): |λt| {tangent:E4} N·s exceeds μ times the committed normal, {bound:E4} N·s");
        }
        Assert.True(firstLoaded >= 0, "guard: the sphere never loaded its seat");
    }
}
