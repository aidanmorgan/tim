using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The sweep gathers each friction block's own rows, wherever they stand among an island's rows, at a cost that follows the
/// rows (ENGINE-SPEED-1), through the solver kernel test interface. Each body is free, weighs 1 kg and slides over a floor that it
/// moves towards at 1 m/s, with friction .5: the floor takes 1 N·s, and friction .5 N·s against the way the body slides.</summary>
public sealed class CoulombBlockTests
{
    private const float Friction = .5f, Tolerance = 1e-4f;

    /// <summary>The way body <paramref name="b"/> slides: a different one for each neighbour, never along one tangent alone.</summary>
    private static Vector3 Way(int b) => (b % 4) switch
    {
        0 => new(.6f, 0f, .8f), 1 => new(-.8f, 0f, .6f), 2 => new(.8f, 0f, -.6f), _ => new(-.6f, 0f, -.8f),
    };

    /// <summary>All normal rows, then every body's tangent along x, then every body's along z: a block's two rows stand as far apart as
    /// the island has bodies. Block numbers count over a whole table, so they start far above 0 and run against the row order.</summary>
    private static RowView Sliding(int bodies, bool secondTangent = true)
    {
        var view = new RowView();
        view.Begin(bodies, 3 * bodies);
        for (var b = 0; b < bodies; b++)
            view.SetBody(b, (uint)(b + 1), 1f, Quaternion.Identity, Vector3.One, 5f * Way(b) - Vector3.UnitY, Vector3.Zero);
        for (var b = 0; b < bodies; b++)
        {
            var normal = view.AddRow(RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax, 0f);
            view.AddEntry(b, Vector3.UnitY, Vector3.Zero);
            view.Lower[normal] = 0f;
        }
        foreach (var tangent in new[] { Vector3.UnitX, Vector3.UnitZ })
            for (var b = 0; b < bodies; b++)
            {
                var row = view.AddRow(RowSoftness.Rigid, RowBoundKind.Coulomb, RowPasses.Relax, 0f);
                view.AddEntry(b, tangent, Vector3.Zero);
                view.Coefficient[row] = Friction; view.CoulombBlock[row] = 1000 - 3 * b;
                if (tangent == Vector3.UnitZ && !secondTangent) view.PassMask[row] = RowPasses.None;
                view.SetNormalRows(row, [b], [1f]);
            }
        return view;
    }

    private static void AssertSlowedBy(Vector3 expected, Vector3 change, int body) =>
        Assert.True((change - expected).Length() < Tolerance, $"body {body}: {change}, not {expected}");

    /// <summary>Failure: a block that misses its second row brakes .5 N·s along x alone; one that takes a neighbour's row turns the
    /// neighbour's brake → each is at least .2 m/s away from the brake straight against the slide.</summary>
    [Fact]
    public void EveryBodyIsBrakedStraightAgainstItsOwnSlideWhereverItsRowsStand()
    {
        const int bodies = 9;
        var result = new IslandKernel().Solve(Sliding(bodies), SolverPass.Relax);
        for (var b = 0; b < bodies; b++) AssertSlowedBy(Vector3.UnitY - Friction * Way(b), result.DeltaVelocity[b], b);
    }

    /// <summary>Failure: links kept from an earlier, larger solve, or to a row that this pass does not admit → a brake along z.</summary>
    [Fact]
    public void ARowThatThePassLeavesOutBrakesNothingAlsoAfterALargerIsland()
    {
        const int bodies = 3;
        var kernel = new IslandKernel();
        kernel.Solve(Sliding(9), SolverPass.Relax);
        var result = kernel.Solve(Sliding(bodies, secondTangent: false), SolverPass.Relax);
        for (var b = 0; b < bodies; b++)
            AssertSlowedBy(Vector3.UnitY - Friction * MathF.Sign(Way(b).X) * Vector3.UnitX, result.DeltaVelocity[b], b);
    }

    /// <summary>Architecture guard: the sweep's work has no observable but its time, which no test may measure. Failure: every block
    /// walks all rows behind its first → 16 times the visits at 4 times the bodies → each sweep row once at both.</summary>
    [Theory]
    [InlineData(16)]
    [InlineData(64)]
    public void TheSweepVisitsEachFrictionRowOnceHoweverLargeTheIslandIs(int bodies)
    {
        var view = Sliding(bodies);
        Assert.Equal(2 * bodies, new IslandKernel().Solve(view, SolverPass.Relax).BlockVisits);
    }

    /// <summary>Failure: the links are made anew on the heap in every pass → bytes for every solve of a warm kernel.</summary>
    [Fact]
    public void AWarmKernelSweepsWithoutAllocating()
    {
        var kernel = new IslandKernel();
        var view = Sliding(16);
        kernel.Solve(view, SolverPass.Relax);
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        void Again() => kernel.Solve(view, SolverPass.Relax);
        Again();
        Assert.Equal(0, ThreadAllocations.During(Again));
    }
}
