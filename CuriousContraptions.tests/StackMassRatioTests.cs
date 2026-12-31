using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Stacks of light and heavy cubes stand at every mass ratio a player can build, 1,000,000 : 1 included (Physics Core §8,
/// Solver Annex, accurate load ratios).</summary>
public sealed class StackMassRatioTests(ITestOutputHelper output)
{
    /// <summary>§7 Temporary Penetration, 5 mm at any tick; Rest Depth, 1/512 m; the at-rest speed, 0.01 m/s, and spin, 0.02 rad/s.</summary>
    private const float TemporaryPenetration = .005f, RestDepth = 1f / 512f, RestSpeed = .01f, RestSpin = .02f;
    private const float HalfSide = .1f, Drop = 1f;
    /// <summary>What the greatest fall in the scene gives, √(2g × 1 m) = 4.4 m/s, and as much again for a cube a heavy one knocks away.</summary>
    private const float Launched = 8.9f;

    // Cubes of 0.2 m stand on the floor, or the top one falls 1 m onto the rest; from the floor up L is light and H heavy, their masses
    // √ratio and 1/√ratio kg. Each runs 4 s. Outcomes: no cube goes deeper into what is under it than Temporary Penetration at any tick;
    // in the last half second each is at rest, no deeper than Rest Depth, within 10 mm of its place in the stack (a cube pushed out or
    // slid off is a whole 0.2 m away); and none is launched. Failure excluded: a solve that loses the light cube's row beside the heavy
    // one's. The light cube then gives way under the heavy one, which falls ½ g t² = 44 mm in a tenth of a second, or is thrown out.
    [Theory]
    [InlineData("LH")]
    [InlineData("LLH")]
    [InlineData("LHH")]
    [InlineData("HLH")]
    [InlineData("LHL")]
    public void AStackOfLightAndHeavyCubesStands(string stack)
    {
        foreach (var drop in new[] { 0f, Drop })
            foreach (var cadence in new[] { SimulationCadence.Hz120, SimulationCadence.Hz240 })
                foreach (var ratio in new[] { 256f, 4096f, 32768f, 1048576f })
                    Stand(stack, drop, cadence, ratio);
    }

    private void Stand(string stack, float drop, SimulationCadence cadence, float ratio)
    {
        var scene = new LawScene();
        var bodies = new List<GpuBodyId>();
        for (var i = 0; i < stack.Length; i++)
            bodies.Add(scene.Box(new(0f, Place(i) + (i == stack.Length - 1 ? drop : 0f), 0f), new(HalfSide),
                stack[i] == 'H' ? MathF.Sqrt(ratio) : 1f / MathF.Sqrt(ratio), new LawMaterial(0f, .1f, .5f, 0f)));
        var world = scene.Admit(cadence);
        var ticks = 4 * world.TicksPerSecond;
        float deepest = 0f, restDeepest = 0f, fastest = 0f, moving = 0f, turning = 0f, away = 0f;
        world.Step(ticks, (tick, state) =>
        {
            var support = LawScene.BenchY;
            for (var i = 0; i < bodies.Count; i++)
            {
                LawBody cube = state[bodies[i]];
                var (low, top) = Extent(cube);
                var depth = support - low;
                support = top;
                deepest = MathF.Max(deepest, depth);
                fastest = MathF.Max(fastest, (float)cube.Speed);
                if (tick <= ticks - world.TicksPerSecond / 2) continue;
                restDeepest = MathF.Max(restDeepest, depth);
                moving = MathF.Max(moving, (float)cube.Speed); turning = MathF.Max(turning, (float)cube.Spin);
                away = MathF.Max(away, Vector3.Distance(cube.Position, new(0f, Place(i), 0f)));
            }
        });
        var at = $"{stack}, dropped {drop} m, {cadence}, {ratio:F0} : 1";
        output.WriteLine($"{at}: deepest {deepest * 1000f:F3} mm, at rest {restDeepest * 1000f:F3} mm, fastest {fastest:F2} m/s, still moving {moving:E1} m/s {turning:E1} rad/s, away {away * 1000f:F2} mm");
        Assert.True(deepest < TemporaryPenetration, $"{at}: a cube went {deepest * 1000f:F2} mm deep");
        Assert.True(restDeepest < RestDepth, $"{at}: a cube rests {restDeepest * 1000f:F2} mm deep");
        Assert.True(moving < RestSpeed && turning < RestSpin, $"{at}: a cube still moves at {moving:E1} m/s, {turning:E1} rad/s");
        Assert.True(away < .01f, $"{at}: a cube rests {away * 1000f:F1} mm from its place");
        Assert.True(fastest < Launched, $"{at}: a cube reached {fastest:F1} m/s");
    }

    private static float Place(int i) => LawScene.BenchY + HalfSide + 2f * HalfSide * i;

    private static (float Low, float Top) Extent(LawBody cube)
    {
        float low = float.PositiveInfinity, top = float.NegativeInfinity;
        for (var c = 0; c < 8; c++)
        {
            var corner = new Vector3((c & 1) == 0 ? -HalfSide : HalfSide, (c & 2) == 0 ? -HalfSide : HalfSide, (c & 4) == 0 ? -HalfSide : HalfSide);
            var y = cube.Position.Y + Vector3.Transform(corner, cube.Rotation).Y;
            low = MathF.Min(low, y); top = MathF.Max(top, y);
        }
        return (low, top);
    }
}
