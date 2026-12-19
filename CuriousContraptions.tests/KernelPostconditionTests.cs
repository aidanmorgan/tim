using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL (epics.md, story ENGINE-ROW-KERNEL, kernel postconditions; Physics Core §5.5 kernel contract) through
/// the solver kernel test interface: <c>Solve(view, pass)</c> on views built as the view type. Each built body is a free 1 kg body
/// with unit principal moments; h = 1/480 s.</summary>
public sealed class KernelPostconditionTests
{
    private const float Step = 1f / 480f;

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
    // Owner-delegated exception (coordinator, 19 December 2026): admission refuses non-finite input (PhysicsDeclarationValues.cs:159-161,
    // :389-391), so this numerical-recovery guard fires only on a mid-Run numerical failure, the numerical recovery inside one
    // algorithm that AGENTS.md allows.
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
