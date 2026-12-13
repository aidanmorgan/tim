using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL's exact solve on stacked contacts (Physics Core §8, Solver Annex: Terms, Rank, Termination). Before the
/// refinement step and the f32 rank tolerance, a face of stacked contacts whose normal tilts slightly gave hard pivots of a few 10⁻⁴ of
/// their row, the f32 face solve then missed its own minimiser by up to 7·10⁻³ m/s and its multipliers by several N·s, phase 2 released
/// rows whose true multiplier was positive, and the face history repeated: the solve stalled and ended by the stop rule, which keeps
/// the bounds but not the targets (run log E22).</summary>
public sealed class StackedContactSolveTests
{
    private const float Step = 1f / 480f;
    private const float Gravity = 9.81f;
    /// <summary>The kernel residual ε_v (Solver Annex, Box rows): every row the final face holds meets its target within it.</summary>
    private const float KernelResidual = 1e-4f;

    /// <summary>A 0.2 m, 1 kg box resting on static geometry (its four bottom corners, each a <c>Soft(60, 10)</c> unilateral row 0.1 mm
    /// deep, with gravity's impulse applied) under a 1 kg solid cylinder (radius 0.1 m, height 0.2 m) whose axis tilts
    /// <paramref name="tilt"/> rad about x, falling at 2.96 m/s with 5.7 mm between its bottom face and the box's top: four
    /// <c>Speculative</c> unilateral rows at the rim points of its bottom face along its own x and z axes, normal its axis, target
    /// −s/h with s = gap + 0.2 mm. Push targets the floor rows' capped bias; Relax targets 0.</summary>
    private static RowView FallingCylinderOnRestingBox(float tilt, SolverPass pass)
    {
        const float half = .1f, radius = .1f, height = .2f, gap = .0057f;
        var view = new RowView { Step = Step };
        view.Begin(2, 8);
        var boxCentre = new Vector3(0f, half, 0f);
        var frame = Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt);
        var axis = Vector3.Transform(Vector3.UnitY, frame);
        var cylinderCentre = new Vector3(0f, 2f * half + gap + height / 2f, 0f);
        var boxMoment = (2f * half) * (2f * half) * 2f / 12f;
        var crossMoment = (3f * radius * radius + height * height) / 12f;
        var axialMoment = radius * radius / 2f;
        view.SetBody(0, 1, 1f, Quaternion.Identity, new(1f / boxMoment), new(0f, -Gravity * Step, 0f), Vector3.Zero);
        view.SetBody(1, 2, 1f, frame, new(1f / crossMoment, 1f / axialMoment, 1f / crossMoment), new(0f, -2.96f, 0f), Vector3.Zero);
        var floorTarget = pass == SolverPass.Push ? RowAssembly.PushTarget(-1e-4f, 60f, 10f, Step, 0f) : 0f;
        foreach (var (x, z) in new[] { (-half, -half), (half, -half), (half, half), (-half, half) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, floorTarget);
            view.AddEntry(0, Vector3.UnitY, Vector3.Cross(new Vector3(x, 0f, z) - boxCentre, Vector3.UnitY));
            view.Lower[row] = 0f;
        }
        var target = -(gap + ContactRowAssembly.SpeculativeSlop) / Step;
        foreach (var rim in new[] { Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitZ })
        {
            var point = cylinderCentre - axis * (height / 2f) + Vector3.Transform(rim, frame) * radius;
            var row = view.AddRow(RowSoftness.Speculative, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, target);
            view.AddEntry(0, -axis, -Vector3.Cross(point - boxCentre, axis));
            view.AddEntry(1, axis, Vector3.Cross(point - cylinderCentre, axis));
            view.Lower[row] = 0f;
        }
        return view;
    }

    // A stalled solve leaves its targets unmet, so a resting stack sinks or jitters (failure excluded). With the cylinder's axis tilted
    // 2.4·10⁻⁴ rad, the box's columns carry hard-row entries of that size; the solve must end converged (no stall, no work-cap stop, read
    // through the solver diagnostics), with every contact row at or above its target within the kernel residual ε_v. The untilted
    // cylinder is the control: no small pivot arises.
    [Theory]
    [InlineData(2.4e-4f, false)]
    [InlineData(2.4e-4f, true)]
    [InlineData(0f, false)]
    [InlineData(0f, true)]
    public void AFallingCylinderOnARestingBoxConvergesAndMeetsEveryContactTarget(float tilt, bool relax)
    {
        var pass = relax ? SolverPass.Relax : SolverPass.Push;
        var view = FallingCylinderOnRestingBox(tilt, pass);
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        var result = new IslandKernel().Solve(view, pass);
        diagnostics.RecordSolve(pass, view, result);
        diagnostics.EndTick();

        Assert.False(result.Discarded);
        Assert.Equal((0, 0), (diagnostics.Stalls(0), diagnostics.WorkCapStops(0)));
        var velocity = new Vector3[2]; var spin = new Vector3[2];
        for (var b = 0; b < 2; b++) { velocity[b] = view.Velocity[b] + result.DeltaVelocity[b]; spin[b] = view.Spin[b] + result.DeltaSpin[b]; }
        for (var r = 0; r < view.RowCount; r++)
            Assert.True(view.RowVelocity(r, velocity, spin) >= view.Target[r] - KernelResidual,
                $"contact row {r} moves at {view.RowVelocity(r, velocity, spin)} m/s against its target {view.Target[r]} m/s");
    }
}
