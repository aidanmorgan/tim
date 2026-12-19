using System.Numerics;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL's exact solve on stacked contacts (Physics Core §8, Solver Annex: Terms, Rank, Termination). Before the
/// refinement step and the f32 rank tolerance, a face of stacked contacts whose normal tilts slightly gave hard pivots of a few 10⁻⁴ of
/// their row, the f32 face solve then missed its own minimiser by up to 7·10⁻³ m/s and its multipliers by several N·s, phase 2 released
/// rows whose true multiplier was positive, and the face history repeated: the solve stalled and ended by the stop rule, which keeps
/// the bounds but not the targets, so a landing stack sinks or jitters (run log of spec-engine-row-kernel, E22).</summary>
public sealed class StackedContactSolveTests(ITestOutputHelper output)
{
    /// <summary>Physics Core §7: Temporary Penetration 5 mm; δ_rest = 1/512 m, the deepest a contact may rest; at rest under 0.01 m/s
    /// and 0.02 rad/s held for 0.5 s.</summary>
    private const float TemporaryPenetration = .005f, RestDepth = 1f / 512f, RestSpeed = .01f, RestSpin = .02f;

    // A falling cylinder lands flat on a resting box and the stack settles (failure excluded: a stalled landing solve ending by the
    // stop rule, which keeps the bounds but not the targets, so a contact is left closing at up to v_push, 0.15 m/s, and the stack never
    // holds under 0.01 m/s, or sinks). A 0.2 m, 1 kg box rests on a static floor; a 1 kg solid cylinder (radius 0.1 m, height 0.2 m)
    // stands above it, its axis tilted 2.4·10⁻⁴ rad about x, its bottom face 0.447 m above the box's top, so it lands at 2.96 m/s on
    // its rim (pair e = 0, μ = 0.5). Precondition, a setup read of the assembled rows: at the landing's first substep a box–cylinder
    // contact normal tilts off vertical by at least 10⁻⁴ rad (the low end of the "few 10⁻⁴" pivots above; 2.8·10⁻³ observed), so the
    // box's columns carry small hard-row entries, the small-pivot face the refinement step exists for (an upright cylinder lands with
    // a 2.2·10⁻⁴ rad tilt as well, so it is no control). Within the 3 s guard both bodies come to rest; no contact goes deeper than
    // Temporary Penetration at any tick, none rests deeper than δ_rest, and once at rest the stack stays at rest to the end of the Run. Every solve
    // converges: the solver diagnostics interface reports no stall and no work-cap stop over the Run (its output, asserted directly,
    // since a stall the stop rule ends within its bounds need not move the stack past the bounds above).
    [Fact]
    public void AFallingCylinderLandsOnARestingBoxAndTheStackSettles()
    {
        const float half = .1f, radius = .1f, halfHeight = .1f, gap = .447f, tilt = 2.4e-4f;
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(2f, .5f, 2f), material: material);
        var box = scene.Box(new(0f, half, 0f), new(half), 1f, material);
        var cylinder = scene.Cylinder(new(0f, 2f * half + gap + halfHeight, 0f), radius, halfHeight, 1f, material,
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt));
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var landing = float.NaN;
        void Hook(WorkshopPhysicsEngine run) => run.RowAssembled = (_, table, _) =>
        {
            if (!float.IsNaN(landing)) return;
            for (var r = 0; r < table.Count; r++)
            {
                if (table.Key[r].Family != RowFamily.ContactNormal || table.EntryCount[r] != 2) continue;
                var n = table.EntryTranslation[table.EntryStart[r]];
                var normalTilt = MathF.Asin(MathF.Min(1f, MathF.Sqrt(n.X * n.X + n.Z * n.Z) / n.Length()));
                landing = float.IsNaN(landing) ? normalTilt : MathF.Max(landing, normalTilt);
            }
        };
        static float Lowest(LawBody b)
        {
            var lowest = float.PositiveInfinity;
            for (var i = 0; i < 8; i++)
                lowest = MathF.Min(lowest, (b.Position + Vector3.Transform(new Vector3((i & 1) == 0 ? -half : half,
                    (i & 2) == 0 ? -half : half, (i & 4) == 0 ? -half : half), b.Rotation)).Y);
            return lowest;
        }
        static float Bottom(LawBody c)
        {
            var axis = Vector3.Transform(Vector3.UnitY, c.Rotation);
            return c.Position.Y - MathF.Abs(axis.Y) * halfHeight - radius * MathF.Sqrt(MathF.Max(0f, 1f - axis.Y * axis.Y));
        }
        float deepest = 0f, restDeepest = 0f;
        int still = 0, settled = -1, movedAfter = 0, stops = 0;
        world.Step(3 * world.TicksPerSecond, (tick, state) =>
        {
            for (var s = 0; s < engine.RowDiagnostics.Substeps; s++)
                stops += engine.RowDiagnostics.Stalls(s) + engine.RowDiagnostics.WorkCapStops(s);
            var (b, c) = (state[box], state[cylinder]);
            var depth = MathF.Max(-Lowest(b), (b.Position.Y + half) - Bottom(c));
            deepest = MathF.Max(deepest, depth);
            var resting = b.Speed < RestSpeed && b.Spin < RestSpin && c.Speed < RestSpeed && c.Spin < RestSpin;
            still = resting ? still + 1 : 0;
            if (settled < 0 && still >= world.TicksPerSecond / 2) settled = tick;
            if (settled < 0) return;
            if (!resting) movedAfter++;
            restDeepest = MathF.Max(restDeepest, depth);
        }, prepare: run => { engine = run; Hook(run); });
        output.WriteLine($"landing normal tilt {landing:E3} rad: deepest {deepest * 1000:F3} mm, at rest from tick {settled}, rest depth " +
            $"{restDeepest * 1000:F3} mm, ticks moving after rest {movedAfter}, solver stops {stops}");
        Assert.True(landing >= 1e-4f, $"precondition: the landing's contact normals tilt {landing:E3} rad, too little for a small pivot");
        Assert.True(settled >= 0, "guard: the stack did not come to rest within the 3 s guard");
        Assert.True(deepest < TemporaryPenetration, $"a contact reached {deepest * 1000:F3} mm deep");
        Assert.True(restDeepest <= RestDepth, $"at rest a contact is {restDeepest * 1000:F3} mm deep");
        Assert.Equal(0, movedAfter);
        Assert.True(stops == 0, $"the solver diagnostics report {stops} stalls and work-cap stops");
    }
}
