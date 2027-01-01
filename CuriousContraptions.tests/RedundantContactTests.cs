using System.Numerics;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The exact solve on more touching contacts than hold the bodies (Physics Core §8, Solver Annex, Termination), read on built
/// views: a Run cannot be given the choice of contacts a solve starts from, or contacts at the edge of the rank decision.</summary>
public sealed class RedundantContactTests(ITestOutputHelper output)
{
    private const float HalfSide = .1f, Mass = 1f;
    private const int Stacks = 1000, Boxes = 4;

    // A 1 kg box of half-size 0.1 m rests on four corner contacts and is pushed down with 1 N·s through a point 0.06 m towards one
    // corner along both sides. Three corners fix the box, so one of the four is redundant. The three without the pushed corner cannot
    // carry the push, so whichever corner the factor leaves out, the push towards that corner needs another choice. Outcomes: the box
    // does not move (a kept contact that pulls, or one dropped with its load, lets it turn at about 0.06 N·s·m ÷ (1 kg × 0.04 m² ÷ 6) =
    // 9 rad/s; the bound is a hundredth of the at-rest spin 0.02 rad/s); no contact pulls; and the contacts carry the push and its
    // moment within 1 per cent (a load left on the wrong corner is off by at least the 0.1 a push at 0.06 m gives a corner).
    // The corners share the push as evenly as that balance allows. Every valid share is one of them plus t, −t, −t, t along the four
    // corners. At 0.06 m the evenest would pull at the far corner, so it carries nothing: 0.6, 0.2, 0.2, 0 N·s. At 0.02 m it is 0.35,
    // 0.25, 0.25, 0.15. Failure excluded: a share at the end of that range, where the corners beside the pushed one carry nothing at
    // 0.06 m, or at 0.02 m they or the far one do; some corner is then off by at least 0.15. The bound is 0.05.
    [Theory]
    [InlineData(.06f, .6f, .2f, 0f)]
    [InlineData(.02f, .35f, .25f, .15f)]
    public void TheFourCornersOfAFaceShareAPushTowardsAnyOfThem(float offset, float pushed, float beside, float far)
    {
        for (var corner = 0; corner < 4; corner++)
        {
            float x = (corner & 1) == 0 ? -offset : offset, z = (corner & 2) == 0 ? -offset : offset;
            var solver = Box(x, z);
            var end = solver.Solve();
            float push = 0f, momentX = 0f, momentZ = 0f;
            for (var r = 0; r < 4; r++)
            {
                push += solver.Lambda[r];
                momentX += solver.Lambda[r] * CornerZ(r); momentZ += solver.Lambda[r] * CornerX(r);
            }
            output.WriteLine($"push at {x} {z}: {end}, corners {solver.Lambda[0]:F3} {solver.Lambda[1]:F3} {solver.Lambda[2]:F3} {solver.Lambda[3]:F3}");
            Assert.Equal(ExactSolveEnd.Converged, end);
            Assert.All(solver.Velocity.Take(6), v => Assert.InRange(v, -2e-4f, 2e-4f));
            Assert.All(solver.Lambda.Take(4), l => Assert.True(l >= 0f, $"a contact pulls with {l} N·s"));
            Assert.InRange(push, .99f, 1.01f);
            Assert.InRange(momentX / z, .99f, 1.01f);
            Assert.InRange(momentZ / x, .99f, 1.01f);
            for (var r = 0; r < 4; r++)
                Assert.Equal(r == corner ? pushed : r == 3 - corner ? far : beside, solver.Lambda[r], .05f);
        }
    }

    // The same box, pushed 0.02 m towards each corner, with all four corners on one friction patch. The patch's bound reads only their sum,
    // so they keep the split of the solve: three corners fix the box, and the fourth, which depends on them, carries nothing. Failure
    // excluded: contacts of one patch are shared as well, which gives every corner at least 0.15 N·s. Correct: 0; the bound is a third of
    // the failure. That the other three carry the push and its moment follows from the box standing still.
    [Fact]
    public void TheCornersOfAFaceOnOnePatchKeepTheSplitOfTheSolve()
    {
        for (var corner = 0; corner < 4; corner++)
        {
            var solver = Box((corner & 1) == 0 ? -.02f : .02f, (corner & 2) == 0 ? -.02f : .02f, onePatch: true);
            Assert.Equal(ExactSolveEnd.Converged, solver.Solve());
            output.WriteLine($"push towards corner {corner}: corners {solver.Lambda[0]:F3} {solver.Lambda[1]:F3} {solver.Lambda[2]:F3} {solver.Lambda[3]:F3}");
            Assert.All(solver.Velocity.Take(6), v => Assert.InRange(v, -2e-4f, 2e-4f));
            Assert.InRange(solver.Lambda.Take(4).Min(), 0f, .05f);
        }
    }

    // Stacks of four boxes, each pushed down with 1 N·s, on four contacts each whose normals lean by 1e-5 to 1e-3. That is where the rank
    // decision turns (2^-14 = 6e-5): a contact can be redundant beside one choice of the others and independent beside another. Outcomes:
    // - no solve spends its work cap. Failure excluded: a solve that takes and drops such a contact without end.
    // - in every answer, that of a solve that ended early included, no two boxes approach, no contact pulls and the pushes account for
    //   each box's velocity. Failures excluded: a contact lost or left with a wrong load, so that a box keeps about a quarter of its
    //   push, 0.25 m/s; and a solve that ends early and gives its loads away for a rough start from none, which leaves boxes that approach
    //   at about 0.6 m/s. Correct: 0. The approach may reach two fifths of the smaller failure, 0.1 m/s: that sinks a box by
    //   0.1 m/s ÷ 480 = 0.2 mm in the substep of the solve, a tenth of Rest Depth (1.95 mm), and less than the 0.31 mm that Physics Core
    //   allows a stopped solve (Terms, stop rule). The next test asks what a solve that converged may leave. The velocity that no push
    //   accounts for may reach a tenth of that failure; it stands at 0.020 of these 0.025 m/s.
    // - in the answer of a solve that ended by itself, no contact pushes boxes that part. Failure excluded: a contact pushes 0.25 N·s at
    //   0.25 m/s, 0.06 J; or one that touches within rounding but is nearly redundant is met exactly by a large motion no contact pushes
    //   (0.46 m/s). Correct: 0.
    // - the same for a solve that ended early, with a wider bound: it need not have found which contacts let go, so a push can remain on
    //   one that parts, and the last test asks what follows from it. Failure excluded: the rough start from none, which leaves 0.265 J on
    //   the worst contact of these stacks; the bound is just under half of it.
    // - no answer leaves a stack with more kinetic energy than it had, because its contacts only hold. Failure excluded: a stopped solve
    //   that launches a box. At Launch's bound, 0.49 m/s, one box has 0.12 J; the bound is a tenth.
    [Fact]
    public void AContactAtTheEdgeOfRedundancyCarriesItsLoadOrLetsGo()
    {
        var early = 0;
        float approach = 0f, pull = 0f, unaccounted = 0f, partingWork = 0f, earlyPartingWork = 0f, gained = float.NegativeInfinity;
        for (var seed = 0; seed < Stacks; seed++)
        {
            var solver = LeaningStack(new Random(seed), Boxes);
            var end = solver.Solve();
            Assert.True(end is ExactSolveEnd.Converged or ExactSolveEnd.Stall or ExactSolveEnd.CertificateStop, $"stack {seed} ended as {end}");
            if (end != ExactSolveEnd.Converged) early++;
            gained = MathF.Max(gained, Energy(solver, solver.Velocity, 1f) - Energy(solver, solver.Momentum, -1f));
            var left = Enumerable.Range(0, 6 * solver.BodyCount).Select(k => solver.BodyMass[k] * solver.Velocity[k] - solver.Momentum[k]).ToArray();
            for (var r = 0; r < solver.RowCount; r++)
            {
                for (var j = 6 * solver.RowStart[r]; j < 6 * solver.RowStart[r + 1]; j++)
                    left[6 * solver.EntryBody[j / 6] + j % 6] -= solver.EntryJ[j] * solver.Lambda[r];
                var speed = Speed(solver, r, solver.Velocity);
                approach = MathF.Max(approach, -speed);
                pull = MathF.Max(pull, -solver.Lambda[r]);
                var work = solver.Lambda[r] * speed;
                if (end == ExactSolveEnd.Converged) partingWork = MathF.Max(partingWork, work); else earlyPartingWork = MathF.Max(earlyPartingWork, work);
            }
            // Per unit of mass, and at a corner for the moments.
            for (var k = 0; k < left.Length; k++) unaccounted = MathF.Max(unaccounted, MathF.Abs(left[k]) / solver.BodyMass[k] * (k % 6 < 3 ? 1f : HalfSide));
        }
        output.WriteLine($"{early} of {Stacks} ended early; approach {approach:E1} m/s, pull {pull:E1} N·s, unaccounted {unaccounted:E1} m/s, work on parting contacts {partingWork:E1} J, {earlyPartingWork:E1} J where a solve ended early, energy gained {gained:E1} J");
        Assert.True(early > 0, "precondition: no solve ended early, so the stop rule was not read");
        Assert.True(approach < .1f, $"two boxes approach at {approach} m/s");
        Assert.True(pull <= 0f, $"a contact pulls with {pull} N·s");
        Assert.True(unaccounted < .025f,$"the pushes miss a box's velocity by {unaccounted} m/s");
        Assert.True(partingWork < .006f, $"a parting contact pushes with {partingWork} J");
        Assert.True(earlyPartingWork < .13f, $"a parting contact pushes with {earlyPartingWork} J after a solve that ended early");
        Assert.True(gained < .012f, $"a solve gave a stack {gained} J");
    }

    // More of the same stacks, read for what the solve says of itself: when it ends as converged, no two boxes approach. Failure excluded:
    // a load moves for a contact that is still pressed in, rounding hands it back, and the solve calls the unchanged answer converged.
    // That leaves 0.28 m/s in stack 3608, and 0.014 m/s at the least where it was found in a Run. Correct: 0. The bound is half of 0.014.
    [Fact]
    public void ASolveThatConvergesLeavesNoContactApproaching()
    {
        var converged = 0; var approach = 0f; var worst = 0;
        for (var seed = 0; seed < 4 * Stacks; seed++)
        {
            var solver = LeaningStack(new Random(seed), Boxes);
            if (solver.Solve() != ExactSolveEnd.Converged) continue;
            converged++;
            for (var r = 0; r < solver.RowCount; r++)
                if (-Speed(solver, r, solver.Velocity) is var speed && speed > approach) (approach, worst) = (speed, seed);
        }
        output.WriteLine($"{converged} of {4 * Stacks} converged; approach {approach:E1} m/s, in stack {worst}");
        Assert.True(converged > 2 * Stacks, $"only {converged} solves converged");
        Assert.True(approach < .007f, $"two boxes approach at {approach} m/s in stack {worst}, whose solve converged");
    }

    // The first thousand stacks again, those whose first solve ends early, held by their contacts for one second: gravity, 480 substeps, each with a solve
    // that pushes overlap out at up to 0.15 m/s and one that does not. Outcomes: the boxes do not sink into each other, and the stack
    // never gains energy. Failure excluded: the stopped solve gives its loads away and leaves boxes approaching at about 0.6 m/s. They
    // sink 0.6 m/s ÷ 480 = 1.25 mm in that substep, and pushing them out lifts the four boxes at 0.15 m/s, ½ × 4 kg × (0.15 m/s)² = 45 mJ.
    // Correct: 0 and 0; each bound is just under half of its failure.
    [Fact]
    public void AStackWhoseSolveEndsEarlyNeitherSinksNorIsLiftedInTheNextSecond()
    {
        var early = 0; float deepest = 0f, risen = 0f;
        for (var seed = 0; seed < Stacks; seed++)
        {
            if (LeaningStack(new Random(seed), Boxes).Solve() == ExactSolveEnd.Converged) continue;
            early++;
            var (depth, rise) = OneSecond(LeaningStack(new Random(seed), Boxes));
            deepest = MathF.Max(deepest, depth); risen = MathF.Max(risen, rise);
        }
        output.WriteLine($"{early} stacks; deepest {deepest * 1000:F3} mm, energy risen {risen * 1000:F3} mJ");
        Assert.True(early > 0, "precondition: no solve ended early");
        Assert.True(deepest < 6e-4f, $"a box sinks {deepest * 1000} mm");
        Assert.True(risen < .02f, $"a stack gains {risen * 1000} mJ");
    }

    /// <summary>The greatest overlap, and the greatest rise of the energy above its lowest value before, in one second on the contacts the
    /// stack starts with. Each of the two solves of a substep starts with the contacts it held last.</summary>
    private static (float Deepest, float Risen) OneSecond(ExactRowSolver solver)
    {
        const int substeps = 480;
        const float gravity = 9.81f, step = 1f / substeps, pushOut = .15f;
        var velocity = Enumerable.Range(0, 6 * Boxes).Select(k => solver.Momentum[k] / solver.BodyMass[k]).ToArray();
        var gap = new float[solver.RowCount]; var height = new float[Boxes];
        bool[] pushing = [.. solver.RowActive.Take(solver.RowCount)], holding = [.. pushing];
        float deepest = 0f, risen = 0f, lowest = float.PositiveInfinity;

        void Solve(bool[] active, float push)
        {
            for (var r = 0; r < gap.Length; r++) solver.RowTarget[r] = gap[r] > 0f ? -gap[r] / step : MathF.Min(push, -gap[r] / step);
            for (var k = 0; k < velocity.Length; k++) solver.Momentum[k] = velocity[k] * solver.BodyMass[k];
            active.CopyTo(solver.RowActive, 0);
            solver.Solve();
            Array.Copy(solver.Velocity, velocity, velocity.Length);
            Array.Copy(solver.RowActive, active, active.Length);
        }

        for (var s = 0; s < substeps; s++)
        {
            if (s > 0) for (var b = 0; b < Boxes; b++) velocity[6 * b + 1] -= gravity * step;
            Solve(pushing, pushOut);
            for (var r = 0; r < gap.Length; r++) gap[r] += step * Speed(solver, r, velocity);
            for (var b = 0; b < Boxes; b++) height[b] += step * velocity[6 * b + 1];
            Solve(holding, 0f);
            var energy = Energy(solver, velocity, 1f) + height.Sum(h => Mass * gravity * h);
            risen = MathF.Max(risen, energy - lowest);
            lowest = MathF.Min(lowest, energy);
            deepest = MathF.Max(deepest, -gap.Min());
        }
        return (deepest, risen);
    }

    private static float Speed(ExactRowSolver solver, int r, float[] velocity)
    {
        var speed = 0f;
        for (var j = 6 * solver.RowStart[r]; j < 6 * solver.RowStart[r + 1]; j++) speed += solver.EntryJ[j] * velocity[6 * solver.EntryBody[j / 6] + j % 6];
        return speed;
    }

    /// <summary>½ Σ m·x² (<paramref name="power"/> 1, x a velocity) or ½ Σ x²/m (−1, x a momentum) over the bodies.</summary>
    private static float Energy(ExactRowSolver solver, float[] x, float power) =>
        Enumerable.Range(0, 6 * solver.BodyCount).Sum(k => .5f * x[k] * x[k] * MathF.Pow(solver.BodyMass[k], power));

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
                var at = new Vector3(MathF.Sign(CornerX(c)) * Between(.03f, HalfSide), 0f, MathF.Sign(CornerZ(c)) * Between(.03f, HalfSide));
                var lean = MathF.Exp(Between(MathF.Log(1e-5f), MathF.Log(1e-3f)));
                var towards = Between(0f, 2f * MathF.PI);
                var normal = Vector3.Normalize(new(lean * MathF.Cos(towards), 1f, lean * MathF.Sin(towards)));
                solver.BeginRow(r);
                Contact(solver, b, at - HalfSide * Vector3.UnitY, normal);
                if (b > 0) Contact(solver, b - 1, at + HalfSide * Vector3.UnitY, -normal);
                solver.RowKind[r] = ExactRowKind.Unilateral; solver.RowActive[r] = random.Next(4) != 0; solver.RowTarget[r] = 0f;
                // The normals differ, so each contact is a friction patch of its own.
                solver.RowPatch[r] = r;
            }
        }
        solver.EndRows();
        return solver;
    }

    /// <summary>A 1 kg box pushed down with 1 N·s at (x, z): the momentum p and the moment r × p.</summary>
    private static void Push(ExactRowSolver solver, int box, float x, float z)
    {
        for (var k = 0; k < 3; k++) { solver.BodyMass[6 * box + k] = Mass; solver.BodyMass[6 * box + 3 + k] = Mass * 4f * HalfSide * HalfSide / 6f; }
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

    private static float CornerX(int r) => (r & 1) == 0 ? -HalfSide : HalfSide;
    private static float CornerZ(int r) => (r & 2) == 0 ? -HalfSide : HalfSide;

    /// <summary>A box on its four corners, which press one friction patch or, each on a tile of its own, four.</summary>
    private static ExactRowSolver Box(float x, float z, bool onePatch = false)
    {
        var solver = new ExactRowSolver();
        solver.Begin(1, 4);
        Push(solver, 0, x, z);
        for (var r = 0; r < 4; r++)
        {
            solver.BeginRow(r);
            Contact(solver, 0, new(CornerX(r), 0f, CornerZ(r)), Vector3.UnitY);
            solver.RowKind[r] = ExactRowKind.Unilateral; solver.RowActive[r] = true; solver.RowTarget[r] = 0f;
            solver.RowPatch[r] = onePatch ? 0 : r;
        }
        solver.EndRows();
        return solver;
    }
}
