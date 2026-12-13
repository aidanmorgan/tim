using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The Solver Annex's redundant-row rule through the solver kernel test interface on built views: a dependent equality set
/// whose targets conflict takes the least-squares fit of all its targets, weighted by 1/K_rr, scaled as a whole into its rows' push caps
/// in Push; the dependent row carries λ = 0; and the kernel reports the set's largest position error over its linear rows in metres and
/// its angular rows in radians. The rig is a free 1 kg body (unit principal moments) at rest with two equality rows on one coordinate,
/// the second the first scaled by 2 (a second weld of the same coordinate), so K₂ = 4 K₁ and the fit is hand-derived:
/// minimising (t₁ − x)²/K₁ + (t₂ − 2x)²/(4K₁) gives x = (2t₁ + t₂)/4 for the coordinate's speed.</summary>
public sealed class RedundantRowFitTests
{
    private const float Step = 1f / 480f;

    private static RowView TwoWelds(Vector3 linear, Vector3 angular, RowMeasure measure, float first, float second, float cap,
        float firstError = -.003f, float secondError = .001f)
    {
        var view = new RowView { Step = Step };
        view.Begin(1, 2);
        view.SetBody(0, 1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        foreach (var (target, scale, error) in new[] { (first, 1f, firstError), (second, 2f, secondError) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, target);
            view.AddEntry(0, scale * linear, scale * angular);
            view.Measure[row] = measure; view.PushCap[row] = cap; view.Error[row] = error;
        }
        return view;
    }

    // Conflicting targets 0.04 and 0.12 (consistent would be 0.08): the fitted speed (2 × 0.04 + 0.12)/4 = 0.05 m/s. 10⁻⁶ m/s is the
    // f32 rounding of a one-coordinate solve and excludes the unfitted outcomes, 0.04 (the first row kept) and 0.06 (the second kept),
    // by four orders. The second row is the dependent one (the rank rule keeps the first of two equal pivots) and carries λ = 0.
    [Fact]
    public void ConflictingWeldTargetsMeetAtTheirWeightedLeastSquaresFit()
    {
        var result = new IslandKernel().Solve(TwoWelds(Vector3.UnitX, Vector3.Zero, RowMeasure.Linear, .04f, .12f, RowAssembly.PushSpeed),
            SolverPass.Push);
        Assert.Equal(.05f, result.DeltaVelocity[0].X, 1e-6f);
        Assert.Equal(0f, result.Lambda[1]);
        Assert.Equal(.05f, result.Lambda[0], 1e-6f);
    }

    // A third equality row that moves nothing (a zero Jacobian, K_rr = 0) with its own conflicting target 0.5 is dependent and has no
    // fit of its own: the redundant-row rule leaves it out and still fits the two welds (Solver Annex, redundant rows), so the speed is
    // the welds' fit, 0.05 m/s, within the same 10⁻⁶ m/s (failure excluded: the singular row abandoning the whole fit, leaving the welds
    // at 0.04 m/s, the first row's target).
    [Fact]
    public void ARowThatMovesNothingIsLeftOutOfTheFitAndTheRestAreStillFitted()
    {
        var view = new RowView { Step = Step };
        view.Begin(1, 3);
        view.SetBody(0, 1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        foreach (var (target, scale) in new[] { (.04f, 1f), (.12f, 2f), (.5f, 0f) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, target);
            view.AddEntry(0, scale * Vector3.UnitX, Vector3.Zero);
            view.PushCap[row] = RowAssembly.PushSpeed;
        }
        var result = new IslandKernel().Solve(view, SolverPass.Push);
        Assert.False(result.Discarded);
        Assert.Equal(.05f, result.DeltaVelocity[0].X, 1e-6f);
    }

    // The residual is the set's largest |C|: 0.003 m over its linear rows; none over angular rows. The angular variant reports the
    // same error in radians and none in metres.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheConflictingSetReportsItsLargestErrorByMeasure(bool angular)
    {
        var measure = angular ? RowMeasure.Angular : RowMeasure.Linear;
        var view = TwoWelds(angular ? Vector3.Zero : Vector3.UnitX, angular ? Vector3.UnitX : Vector3.Zero, measure, .04f, .12f,
            RowAssembly.PushSpeed);
        var result = new IslandKernel().Solve(view, SolverPass.Push);
        Assert.Equal(angular ? (0f, .003f) : (.003f, 0f), (result.ResidualMetres, result.ResidualRadians));
    }

    /// <summary>A 0.2 m, 1 kg box sliding along x at <paramref name="slide"/> on static geometry: its four bottom corners are unilateral
    /// contact rows, active from the previous substep, with Relax target 0, and gravity's impulse is applied. After them comes a joint
    /// lock to static geometry at the first corner along the contact normal (an equality row, written with the opposite sign), so the
    /// rank rule keeps the contact and finds the lock dependent through a unilateral row, which the fit leaves to the rank rule. Its
    /// target <paramref name="lockTarget"/> conflicts with the contact unless it is 0.</summary>
    private static RowView SlidingBoxWithRedundantLock(float slide, float lockTarget)
    {
        const float half = .1f;
        var view = new RowView { Step = Step };
        view.Begin(1, 5);
        var moment = (2f * half) * (2f * half) * 2f / 12f;
        view.SetBody(0, 1, 1f, Quaternion.Identity, new(1f / moment), new(slide, -9.81f * Step, 0f), Vector3.Zero);
        foreach (var (x, z) in new[] { (-half, -half), (half, -half), (half, half), (-half, half) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
            view.AddEntry(0, Vector3.UnitY, Vector3.Cross(new Vector3(x, -half, z), Vector3.UnitY));
            view.Lower[row] = 0f;
            view.WarmActive[row] = true;
        }
        view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, lockTarget);
        view.AddEntry(0, -Vector3.UnitY, -Vector3.Cross(new Vector3(-half, -half, -half), Vector3.UnitY));
        return view;
    }

    // A dependent lock that conflicts with contacts must not hand phase 1 the fit's direction solve (failure excluded: the solve
    // returns the velocity of a direction solve instead of the face's, so a sliding body redundantly locked against its supports
    // stops dead or moves at a speed no impulse gave it). No exact row acts along x, so the box keeps its 0.5 m/s slide within the
    // kernel residual ε_v = 10⁻⁴ m/s and its contacts hold within ε_v. Control: a consistent lock target (0) never runs the fit.
    [Theory]
    [InlineData(.01f)]
    [InlineData(0f)]
    public void ARedundantLockAgainstContactsKeepsTheFacesVelocity(float lockTarget)
    {
        const float residual = 1e-4f, slide = .5f;
        var view = SlidingBoxWithRedundantLock(slide, lockTarget);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.False(result.Discarded);
        var velocity = view.Velocity[0] + result.DeltaVelocity[0];
        var spin = view.Spin[0] + result.DeltaSpin[0];
        Assert.True(MathF.Abs(velocity.X - slide) <= residual, $"the box slides at {velocity.X} m/s");
        for (var r = 0; r < 4; r++)
            Assert.True(view.RowVelocity(r, [velocity], [spin]) >= -residual, $"contact row {r} closes at {view.RowVelocity(r, [velocity], [spin])} m/s");
    }

    // Control: consistent targets 0.04 and 0.08 need no fit; the first row's target holds exactly as given and no residual is
    // reported.
    [Fact]
    public void ConsistentWeldTargetsAreKeptAndReportNoResidual()
    {
        var result = new IslandKernel().Solve(TwoWelds(Vector3.UnitX, Vector3.Zero, RowMeasure.Linear, .04f, .08f, RowAssembly.PushSpeed),
            SolverPass.Push);
        Assert.Equal(.04f, result.DeltaVelocity[0].X, 1e-6f);
        Assert.Equal((0f, 0f), (result.ResidualMetres, result.ResidualRadians));
    }

    // Boundary: targets 0.14 and 0.6 fit to 0.22 and 0.44 m/s; the second is past its 0.15 m/s push cap, so the whole fit scales by
    // 0.15/0.44 and the coordinate moves at 0.22 × 0.15/0.44 = 0.075 m/s, the fitted targets still consistent. In Relax the cap does not
    // apply and the fit stands at 0.22 m/s.
    [Theory]
    [InlineData(true, .075f)]
    [InlineData(false, .22f)]
    public void AFitPastItsPushCapIsScaledAsAWholeInPushOnly(bool push, float expected)
    {
        var result = new IslandKernel().Solve(TwoWelds(Vector3.UnitX, Vector3.Zero, RowMeasure.Linear, .14f, .6f, RowAssembly.PushSpeed),
            push ? SolverPass.Push : SolverPass.Relax);
        Assert.Equal(expected, result.DeltaVelocity[0].X, 1e-6f);
    }
}
