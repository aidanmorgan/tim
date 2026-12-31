using System.Numerics;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The Solver Annex's swap between redundant unilateral rows, read on built views: which of a face's touching rows share the
/// load is the exact solve's own output, and no Run observes how many factorisations it took.</summary>
public sealed class RedundantContactSwapTests(ITestOutputHelper output)
{
    private const float Half = .1f, Mass = 1f;

    // A 1 kg box of half-size 0.1 m rests on four corner contacts and is pushed down with 1 N·s through a point 0.06 m towards one
    // corner along both sides. Three corners fix the box, so one of the four is redundant. The three without the pushed corner cannot
    // carry the push, so whichever corner the factor leaves out, the push towards that corner needs another choice. Outcomes: the box
    // does not move (a kept contact that pulls, or one dropped with its load, lets it turn at about 0.06 N·s·m ÷ (1 kg × 0.04 m² ÷ 6) =
    // 9 rad/s; the bound is a hundredth of the at-rest spin 0.02 rad/s); no contact pulls; and the contacts carry the push and its
    // moment within 1 per cent (a load left on the wrong corner is off by at least the 0.1 a push at 0.06 m gives a corner).
    [Fact]
    public void ALoadMovesBetweenTheFourCornersOfAFaceWithoutANewFactor()
    {
        var swaps = 0;
        for (var corner = 0; corner < 4; corner++)
        {
            float x = (corner & 1) == 0 ? -.06f : .06f, z = (corner & 2) == 0 ? -.06f : .06f;
            var solver = Box(x, z);
            var end = solver.Solve();
            float push = 0f, momentX = 0f, momentZ = 0f;
            for (var r = 0; r < 4; r++)
            {
                push += solver.Lambda[r];
                momentX += solver.Lambda[r] * CornerZ(r); momentZ += solver.Lambda[r] * CornerX(r);
            }
            output.WriteLine($"push at {x} {z}: {end}, factors {solver.Factorisations}, swaps {solver.Swaps}, corners " +
                $"{solver.Lambda[0]:F3} {solver.Lambda[1]:F3} {solver.Lambda[2]:F3} {solver.Lambda[3]:F3}");
            swaps += solver.Swaps;
            Assert.Equal(ExactSolveEnd.Converged, end);
            Assert.All(solver.Velocity.Take(6), v => Assert.InRange(v, -2e-4f, 2e-4f));
            Assert.All(solver.Lambda.Take(4), l => Assert.True(l >= 0f, $"a contact pulls with {l} N·s"));
            Assert.InRange(push, .99f, 1.01f);
            Assert.InRange(momentX / z, .99f, 1.01f);
            Assert.InRange(momentZ / x, .99f, 1.01f);
            // Architecture guard: an exchange between redundant contacts keeps the factor. No outcome shows it, and a pile's speed rests on
            // it; an exchange that builds a new one needs three.
            Assert.Equal(1, solver.Factorisations);
        }
        Assert.True(swaps > 0, "precondition: none of the four pushes needed another choice of corners");
    }

    // Stacks of four pushed boxes on four contacts each, whose normals lean by 1e-5 to 1e-3. That is where the rank decision turns (2^-14 =
    // 6e-5), so a contact that stops a tipping box can be independent of the held rows by the old factor and redundant in a new one: about
    // one stack in 200. Outcome: no solve is ended by its work cap of 4 x 16 + 32 = 96 factors. (Many of these ambiguous stacks do repeat
    // a face and end by the stop rule, which is not in question here.) Failure excluded: a solve that lets such a contact stop the box and
    // then drops it again, over and over, always spends the whole cap; in a pile of 120 balls that is 1,500 factors for one solve.
    [Fact]
    public void AContactAtTheEdgeOfRedundancyDoesNotStopABoxOverAndOver()
    {
        var most = 0;
        for (var seed = 0; seed < 1000; seed++)
        {
            var solver = LeaningStack(new Random(seed), 4);
            var end = solver.Solve();
            most = Math.Max(most, solver.Factorisations);
            Assert.True(end != ExactSolveEnd.WorkCapStop, $"stack {seed}: the solve used up its work cap with {solver.Factorisations} factors");
        }
        output.WriteLine($"at most {most} factors");
    }

    private static ExactRowSolver LeaningStack(Random random, int boxes)
    {
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        var solver = new ExactRowSolver();
        solver.Begin(boxes, 4 * boxes);
        for (var b = 0; b < boxes; b++)
        {
            float x = Between(-.08f, .08f), z = Between(-.08f, .08f);
            Push(solver, b, x, z);
            for (var c = 0; c < 4; c++)
            {
                var r = 4 * b + c;
                var at = new Vector3(MathF.Sign(CornerX(c)) * Between(.03f, Half), 0f, MathF.Sign(CornerZ(c)) * Between(.03f, Half));
                var lean = MathF.Exp(Between(MathF.Log(1e-5f), MathF.Log(1e-3f)));
                var towards = Between(0f, 2f * MathF.PI);
                var normal = Vector3.Normalize(new(lean * MathF.Cos(towards), 1f, lean * MathF.Sin(towards)));
                solver.BeginRow(r);
                Contact(solver, b, at - Half * Vector3.UnitY, normal);
                if (b > 0) Contact(solver, b - 1, at + Half * Vector3.UnitY, -normal);
                solver.RowKind[r] = ExactRowKind.Unilateral; solver.RowActive[r] = random.Next(4) != 0; solver.RowTarget[r] = 0f;
            }
        }
        solver.EndRows();
        return solver;
    }

    /// <summary>A 1 kg box pushed down with 1 N·s at (x, z): the momentum p and the moment r × p.</summary>
    private static void Push(ExactRowSolver solver, int box, float x, float z)
    {
        for (var k = 0; k < 3; k++) { solver.BodyMass[6 * box + k] = Mass; solver.BodyMass[6 * box + 3 + k] = Mass * 4f * Half * Half / 6f; }
        float[] momentum = [0f, -1f, 0f, z, 0f, -x];
        momentum.CopyTo(solver.Momentum, 6 * box);
    }

    /// <summary>A contact at <paramref name="at"/> that pushes the box along <paramref name="normal"/>: the Jacobian (n, c × n).</summary>
    private static void Contact(ExactRowSolver solver, int box, Vector3 at, Vector3 normal)
    {
        var e = 6 * solver.AddEntry(box);
        normal.CopyTo(solver.EntryJ, e);
        Vector3.Cross(at, normal).CopyTo(solver.EntryJ, e + 3);
    }

    private static float CornerX(int r) => (r & 1) == 0 ? -Half : Half;
    private static float CornerZ(int r) => (r & 2) == 0 ? -Half : Half;

    private static ExactRowSolver Box(float x, float z)
    {
        var solver = new ExactRowSolver();
        solver.Begin(1, 4);
        Push(solver, 0, x, z);
        for (var r = 0; r < 4; r++)
        {
            solver.BeginRow(r);
            Contact(solver, 0, new(CornerX(r), 0f, CornerZ(r)), Vector3.UnitY);
            solver.RowKind[r] = ExactRowKind.Unilateral; solver.RowActive[r] = true; solver.RowTarget[r] = 0f;
        }
        solver.EndRows();
        return solver;
    }
}
