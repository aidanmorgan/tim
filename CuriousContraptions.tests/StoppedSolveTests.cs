using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL's stop rule and energy certificate (Physics Core §8, Solver Annex, Terms, stop rule) on island views
/// captured from the kernel stepping the fair moving scene and R2 on its own warm-started trajectory (run logs E24 and E25; files in
/// <c>Fixtures/row-views</c>, read by <see cref="RowViewFixtureFile"/>, each file's header naming its capture). Under the earlier rule a
/// stalled exact solve projected its last iterate's multipliers onto their bounds and rebuilt the velocity from them; on a near-degenerate
/// stacked face those multipliers had any size, and the captured stalls returned a body at 338.7 m/s (fair, Push), 38.5 m/s (fair,
/// Relax: step 1 stalled, step 3 converged from the launched friction sweep) and 3.9·10⁶ m/s (R2, step 1, reduced to two bodies). A
/// converged exact solve can also certify a wrong face: R2's step 3, reduced to six bodies, converges 62 J above the energy bound. The
/// failure these cases exclude: a stopped or wrongly converged solve launches a part.</summary>
public sealed class StoppedSolveTests
{
    /// <summary>§7 Launch at the fixtures' default gravity, 9.81 m/s²: a passive body leaves its supports with unpaid speed below
    /// min(g × 0.05 s, √(2g · 1/64 m)) = 0.49 m/s, the speed at which a hop outlasts the shortest release hold.</summary>
    private const float LaunchSpeed = .49f;
    /// <summary>§7 Push-Out Speed, v_push = 0.15 m/s, the envelope's own push-out speed: a stopped solve that leaves no contact closing
    /// faster than it below its target sinks a contact by at most v_push·h ≈ 0.31 mm in its substep, about a sixth of δ_rest.</summary>
    private const float PushOutSpeed = .15f;
    /// <summary>The kernel residual ε_v (Solver Annex, Box rows): every row a converged face holds meets its target within it.</summary>
    private const float KernelResidual = 1e-4f;

    public static TheoryData<string> CapturedStalls => new()
    {
        "fair-tick195-push-stall.view",
        "fair-tick195-relax-stall.view",
        "r2-tick414-step1-stall.view",
    };

    // The whole pass after a stop (in Relax, the stopped step 1, the friction sweep and step 3): no body leaves faster than the
    // fastest body entered plus the Launch bound, and no contact is left closing more than v_push faster than its target.
    [Theory]
    [MemberData(nameof(CapturedStalls))]
    public void AStoppedSolveLaunchesNoPartAndLeavesNoContactClosingFasterThanPushOutSpeed(string fixture)
    {
        var (view, pass) = RowViewFixtureFile.Read(fixture);
        var (result, diagnostics) = SolveRecorded(view, pass);

        Assert.True(diagnostics.Stalls(0) + diagnostics.WorkCapStops(0) > 0, $"{fixture} no longer stops; it no longer exercises the stop rule");
        Assert.False(result.Discarded);
        var (velocity, spin) = After(view, result);
        var before = MaxSpeed(view.Velocity, view.BodyCount);
        var after = MaxSpeed(velocity, view.BodyCount);
        Assert.True(after <= before + LaunchSpeed, $"{fixture}: a body leaves at {after} m/s; the fastest entered at {before} m/s");
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!IsContact(view, r, pass)) continue;
            var speed = view.RowVelocity(r, velocity, spin);
            Assert.True(speed >= view.Target[r] - PushOutSpeed,
                $"{fixture}: contact row {r} moves at {speed} m/s against its target {view.Target[r]} m/s");
        }
    }

    // The stopped exact solve alone (in Relax, step 1: the captured view with its Coulomb and Declared rows masked out of the pass,
    // the row mask L7 uses). Its returned kinetic energy is at most its start velocity's plus the work of its rows' targets, Σ λ·t:
    // each sweep update minimises the solve's dual objective, the kinetic energy less that work.
    [Theory]
    [MemberData(nameof(CapturedStalls))]
    public void AStoppedExactSolveReturnsNoMoreEnergyThanItsStartPlusItsTargetWork(string fixture)
    {
        var (view, pass) = RowViewFixtureFile.Read(fixture);
        MaskSweepRows(view);
        var (result, diagnostics) = SolveRecorded(view, pass);

        Assert.True(diagnostics.Stalls(0) + diagnostics.WorkCapStops(0) > 0, $"{fixture}'s exact solve no longer stops; it no longer exercises the stop rule");
        AssertWithinEnergyBound(fixture, view, pass, result);
    }

    // A converged exact solve whose returned state breaks E(v) ≤ E(v*) + Σ λ·t certified a wrong face: R2's step 3, reduced to six
    // bodies, converges 62 J above that bound and returns a body 10.6 m/s faster. The energy certificate stops it, and the stop rule
    // returns a state within the bound.
    [Fact]
    public void AnExactSolveThatBreaksTheEnergyCertificateEndsByTheStopRuleAndLaunchesNoPart()
    {
        const string fixture = "r2-tick414-step3-certificate.view";
        var (view, pass) = RowViewFixtureFile.Read(fixture);
        var (result, diagnostics) = SolveRecorded(view, pass);

        AssertWithinEnergyBound(fixture, view, pass, result);
        Assert.Equal((1, 0, 0), (diagnostics.CertificateStops(0), diagnostics.Stalls(0), diagnostics.WorkCapStops(0)));
    }

    // Control: a solve that does not stop returns its face minimiser, as before the stop rule changed, and its returned state meets
    // the energy certificate. Read through the optimality conditions: every contact multiplier non-negative, every contact at or above
    // its target, and every loaded contact at its target, within the kernel residual. The captured view is the fair scene's same
    // three-box stack two substeps earlier.
    [Fact]
    public void ANonStoppingSolveReturnsItsFaceMinimiser()
    {
        var (view, pass) = RowViewFixtureFile.Read("fair-tick195-push-converged.view");
        var (result, diagnostics) = SolveRecorded(view, pass);

        Assert.Equal((0, 0, 0), (diagnostics.CertificateStops(0), diagnostics.Stalls(0), diagnostics.WorkCapStops(0)));
        var (velocity, spin) = After(view, result);
        var loaded = 0;
        for (var r = 0; r < view.RowCount; r++)
        {
            if (!IsContact(view, r, pass)) continue;
            var slack = view.RowVelocity(r, velocity, spin) - view.Target[r];
            Assert.True(result.Lambda[r] >= 0f, $"contact row {r} pulls with λ = {result.Lambda[r]} N·s");
            Assert.True(slack >= -KernelResidual, $"contact row {r} is left {slack} m/s short of its target");
            if (result.Lambda[r] > 0f)
            {
                loaded++;
                Assert.True(slack <= KernelResidual, $"loaded contact row {r} separates at {slack} m/s above its target");
            }
        }
        Assert.True(loaded > 0, "the control's stack carries no contact load");
    }

    /// <summary>E(after) ≤ E(start) + Σ λ·t + ½·m_min·v_L², the allowance being the island's lightest body at the Launch bound, so any
    /// launch of any part exceeds it; and no body leaves faster than the fastest entered plus the Launch bound.</summary>
    private static void AssertWithinEnergyBound(string fixture, RowView view, SolverPass pass, KernelResult result)
    {
        Assert.False(result.Discarded);
        var (velocity, spin) = After(view, result);
        var start = 0f; var end = 0f; var lightest = float.PositiveInfinity;
        for (var b = 0; b < view.BodyCount; b++)
        {
            start += KineticEnergy(view, b, view.Velocity[b], view.Spin[b]);
            end += KineticEnergy(view, b, velocity[b], spin[b]);
            lightest = MathF.Min(lightest, 1f / view.InverseMass[b]);
        }
        var work = 0f;
        for (var r = 0; r < view.RowCount; r++) if (Admitted(view, r, pass)) work += result.Lambda[r] * view.Target[r];
        var allowance = .5f * lightest * LaunchSpeed * LaunchSpeed;
        Assert.True(end <= start + work + allowance,
            $"{fixture}: kinetic energy {end} J after the solve, {start} J at its start, target work {work} J");
        var before = MaxSpeed(view.Velocity, view.BodyCount);
        var after = MaxSpeed(velocity, view.BodyCount);
        Assert.True(after <= before + LaunchSpeed, $"{fixture}: a body leaves at {after} m/s; the fastest entered at {before} m/s");
    }

    private static void MaskSweepRows(RowView view)
    {
        for (var r = 0; r < view.RowCount; r++)
            if (view.Bound[r] == RowBoundKind.Coulomb || view.Softness[r] == RowSoftness.Declared) view.Masked[r] = true;
    }

    private static (KernelResult Result, SolverDiagnostics Diagnostics) SolveRecorded(RowView view, SolverPass pass)
    {
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        var result = new IslandKernel().Solve(view, pass);
        diagnostics.RecordSolve(pass, view, result);
        diagnostics.EndTick();
        return (result, diagnostics);
    }

    private static bool Admitted(RowView view, int r, SolverPass pass) =>
        (view.PassMask[r] & (RowPasses)(1 << (int)pass)) != 0 && !view.Masked[r] &&
        view.Bound[r] != RowBoundKind.Coulomb && view.Softness[r] != RowSoftness.Declared;

    private static bool IsContact(RowView view, int r, SolverPass pass) =>
        Admitted(view, r, pass) && view.Softness[r] is RowSoftness.Soft or RowSoftness.Speculative && view.Lower[r] == 0f &&
        float.IsPositiveInfinity(view.Upper[r]);

    private static (Vector3[] Velocity, Vector3[] Spin) After(RowView view, KernelResult result)
    {
        var velocity = new Vector3[view.BodyCount]; var spin = new Vector3[view.BodyCount];
        for (var b = 0; b < view.BodyCount; b++)
        {
            velocity[b] = view.Velocity[b] + result.DeltaVelocity[b];
            spin[b] = view.Spin[b] + result.DeltaSpin[b];
        }
        return (velocity, spin);
    }

    private static float MaxSpeed(Vector3[] velocity, int bodies)
    {
        var max = 0f;
        for (var b = 0; b < bodies; b++) max = MathF.Max(max, velocity[b].Length());
        return max;
    }

    private static float KineticEnergy(RowView view, int b, Vector3 velocity, Vector3 spin)
    {
        var energy = .5f * velocity.LengthSquared() / view.InverseMass[b];
        var inverse = view.InversePrincipalMoment[b];
        for (var k = 0; k < 3; k++)
        {
            var moment = k == 0 ? inverse.X : k == 1 ? inverse.Y : inverse.Z;
            var about = Vector3.Dot(view.PrincipalAxis[3 * b + k], spin);
            if (moment > 0f) energy += .5f * about * about / moment;
        }
        return energy;
    }
}
