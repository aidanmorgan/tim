using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Walls and pyramids of equal bricks, and a pyramid of Weights: many contacts in one island of which most are redundant (Physics Core §8, Solver Annex,
/// Termination).</summary>
public sealed class StandingWallTests(ITestOutputHelper output)
{
    /// <summary>§7: Rest Depth, 1/512 m; Temporary Penetration, 5 mm, here how far a brick may shift sideways.</summary>
    private const float RestDepth = 1f / 512f, Shift = .005f;
    private const float Length = .4f, Height = .2f, Pitch = .401f;

    public enum Bond { ShiftedByAQuarter, ClosedByHalfBricks, Pyramid }

    // Bricks of 0.2 m in height stand on each other for a Run of 30 s, each set off by up to the given distance and turned a little.
    // Outcomes: no brick sinks deeper than Rest Depth into the course below it, shifts by 5 mm, or still moves at the end: all sleep. At
    // most one exact solve in twenty ends early. Failure excluded: a solve that hands the load round between redundant contacts until it
    // meets an earlier choice again. Then 65 to 89 of 100 solves end early, by a rule that keeps no contact's speed, and the wall is 2.5
    // to 3.6 mm deep in the floor within a tenth of a second.
    [Theory]
    [InlineData(Bond.ShiftedByAQuarter, 0f, 0)]
    [InlineData(Bond.ShiftedByAQuarter, .003f, 5)]
    [InlineData(Bond.ClosedByHalfBricks, 0f, 0)]
    [InlineData(Bond.ClosedByHalfBricks, .0003f, 3)]
    [InlineData(Bond.ClosedByHalfBricks, .001f, 4)]
    [InlineData(Bond.Pyramid, 0f, 0)]
    [InlineData(Bond.Pyramid, .001f, 4)]
    public void AWallOfEqualBricksStandsAndFallsAsleep(Bond bond, float setOff, int seed)
    {
        var wall = Build(bond, setOff, new Random(seed));
        var world = wall.Scene.Admit();
        var ticks = 30 * world.TicksPerSecond;
        float deepest = 0f, shifted = 0f; int early = 0, solves = 0, asleep = 0;
        WorkshopPhysicsEngine engine = null!;
        world.Step(ticks, (tick, state) =>
        {
            for (var s = 0; s < engine.RowDiagnostics.Substeps; s++)
                early += engine.RowDiagnostics.Stalls(s) + engine.RowDiagnostics.WorkCapStops(s) + engine.RowDiagnostics.CertificateStops(s);
            solves += engine.RowDiagnostics.Solves.Length;
            var support = 0f;
            foreach (var course in wall.Bricks.GroupBy(b => b.Course))
            {
                var drops = course.Select(b => b.At.Y - state[b.Body].Position.Y).ToArray();
                deepest = MathF.Max(deepest, drops.Max() - support);
                support = drops.Min();
                shifted = MathF.Max(shifted, course.Max(b => Sideways(state[b.Body].Position - b.At)));
            }
            if (tick == ticks) asleep = wall.Bricks.Count(b => state.Asleep(b.Body));
        }, prepare: run => engine = run);
        output.WriteLine($"deepest {deepest * 1000f:F2} mm, shifted {shifted * 1000f:F2} mm, asleep {asleep} of {wall.Bricks.Count}, {early} of {solves} solves ended early");
        Assert.True(deepest < RestDepth, $"a brick sank {deepest * 1000f:F2} mm into the course below");
        Assert.True(shifted < Shift, $"a brick shifted by {shifted * 1000f:F2} mm");
        Assert.Equal(wall.Bricks.Count, asleep);
        Assert.True(20 * early <= solves, $"{early} of {solves} solves ended early");
    }

    // Thirty Weights as a player puts them down, 16, 9, 4 and 1, 0.8 m apart, each over the middle of four, a few centimetres above them.
    // Outcomes: 2 s later all sleep, none 5 mm beside its place. Failure excluded: a contact between the round sides of two Weights that
    // only stand on each other. It pushes them apart by 2 to 6 mm a second, so none ever sleeps, and the machine runs six times too slowly.
    [Fact]
    public void APyramidOfWeightsFallsAsleepWhereItWasPut()
    {
        float[] courses = [PlayRun.Bench, .1f, .7f, 1.3f];
        var weights = new List<WorkshopGenericInstance>();
        for (var course = 0; course < courses.Length; course++)
        {
            var side = courses.Length - course;
            for (var place = 0; place < side * side; place++)
                weights.Add(PlayRun.Part("weight", (ulong)weights.Count + 1,
                    new((place % side - (side - 1) / 2f) * .8f, courses[course], (place / side - (side - 1) / 2f) * .8f)));
        }
        var world = PlayRun.Thrown(PlayRun.Scene([.. weights]));
        var end = world.Step(2 * PlayRun.Hz);
        var shifted = weights.Max(weight => Sideways(end[weight.Id].Position - world.Initial(weight.Id).Position));
        var asleep = weights.Count(weight => end.Asleep(weight.Id));
        output.WriteLine($"shifted {shifted * 1000f:F2} mm, asleep {asleep} of {weights.Count}");
        Assert.True(shifted < Shift, $"a Weight shifted by {shifted * 1000f:F2} mm");
        Assert.Equal(weights.Count, asleep);
    }

    // Thirty Dominoes lying in four courses of 8, 7, 8 and 7, as a playtest built them, dropped a few centimetres onto each other. All
    // stand in one plane, and nothing pushes them out of it. Outcomes: in a Run of 30 s none is ever 5 mm out of it (Shift, as for the
    // other walls; a pixel of the nearest view, 8 m on 900 pixels, is 8.9 mm), and at the end each lies at the height of its course,
    // 0.16 m a course, and sleeps. Failure excluded: a Domino that lies on two raised dots, so that it balances on a line. This wall then
    // leans out of its plane, is down after 3 s, and its farthest Domino lies 1.4 m in front of it. Not caught: friction that comes back
    // across the wall (ENGINE-SOLVER-STALL in the deferred work). It moves these Dominoes by less than the 5 mm.
    [Fact]
    public void AWallOfDominoesStandsInItsPlaneAndFallsAsleep()
    {
        var dominoes = new List<WorkshopGenericInstance>();
        var courses = new List<int>();
        for (var course = 0; course < 4; course++)
            for (var (place, count) = (0, 8 - course % 2); place < count; place++)
            {
                dominoes.Add(PlayRun.Part("domino", (ulong)dominoes.Count + 1, new((place - (count - 1) / 2f) * 1.2f, -.3f + .4f * course, 0f),
                    PlayRun.Turn(Vector3.UnitZ, 90f)));
                courses.Add(course);
            }
        var beside = 0f;
        var end = PlayRun.Thrown(PlayRun.Scene([.. dominoes])).Step(30 * PlayRun.Hz,
            (_, state) => beside = MathF.Max(beside, dominoes.Max(domino => MathF.Abs(state[domino.Id].Position.Z))));
        var off = dominoes.Zip(courses, (domino, course) => MathF.Abs(end[domino.Id].Position.Y - (PlayRun.Bench + .08f + .16f * course))).Max();
        var asleep = dominoes.Count(domino => end.Asleep(domino.Id));
        output.WriteLine($"{beside * 1000f:F2} mm out of the plane, {off * 1000f:F2} mm off its course, asleep {asleep}");
        Assert.True(beside < Shift, $"a Domino stood {beside * 1000f:F2} mm out of the wall's plane");
        Assert.True(off < Shift, $"a Domino lies {off * 1000f:F2} mm off the height of its course");
        Assert.Equal(dominoes.Count, asleep);
    }

    // Every second course is shifted by half a pitch, 0.2005 m, so the middle of its last brick lies 0.5 mm past the end of the brick
    // below, which ends 0.2 m from its middle. The last brick of the top course carries nothing that holds it and tips over that edge:
    // it starts 5 mrad past its balance over the edge and turns away from it at √(g × 0.1 m ÷ (0.0167 + 0.01) m²) = 6.1 per second, so it
    // leans 0.05 rad after cosh⁻¹(11) ÷ 6.1 = 0.5 s. Failure excluded: a solve that keeps a contact which pulls, or leaves the solution
    // before the edge carries alone; the brick then stays up.
    [Fact]
    public void ABrickWithItsMiddlePastTheEdgeTips()
    {
        var scene = Floor();
        GpuBodyId last = default;
        for (var course = 0; course < 6; course++)
            for (var place = 0; place < 4; place++)
                last = scene.Box(new((place + (course & 1) * .5f) * Pitch, (course + .5f) * Height, 0f), new(Length / 2f, Height / 2f, Height / 2f), 1f, Material);
        var world = scene.Admit();
        var tipped = 0;
        world.Step(world.TicksPerSecond, (tick, state) =>
        {
            if (tipped == 0 && Vector3.Transform(Vector3.UnitY, state[last].Rotation).Y < MathF.Cos(.05f)) tipped = tick;
        });
        output.WriteLine($"leans 0.05 rad after {tipped} ticks of {world.TicksPerSecond} a second");
        Assert.InRange(tipped, world.TicksPerSecond / 4, 3 * world.TicksPerSecond / 4);
    }

    private static readonly LawMaterial Material = new(0f, .1f, .5f, 0f);

    private readonly record struct Brick(GpuBodyId Body, Vector3 At, int Course);

    private static LawScene Floor()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(8f, .5f, 8f), material: Material);
        return scene;
    }

    private static (LawScene Scene, List<Brick> Bricks) Build(Bond bond, float setOff, Random random)
    {
        var scene = Floor();
        var bricks = new List<Brick>();
        foreach (var (at, length, course) in Places(bond))
        {
            float Off() => setOff * (2f * random.NextSingle() - 1f);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .3f * Off());
            // Bricks of one course stand 1 mm apart, so none is set off by more than 0.3 mm along the wall.
            var place = at + new Vector3(Math.Clamp(Off(), -.0003f, .0003f), 0f, Off());
            bricks.Add(new(scene.Box(place, new(length / 2f, Height / 2f, Height / 2f), 2.5f * length, Material, turn), place, course));
        }
        return (scene, bricks);
    }

    /// <summary>Six courses of four bricks, the closed bond with a half brick at both ends of every second course; or a pyramid of 28 cubes.</summary>
    private static IEnumerable<(Vector3 At, float Length, int Course)> Places(Bond bond)
    {
        var courses = bond == Bond.Pyramid ? 7 : 6;
        for (var course = 0; course < courses; course++)
        {
            var y = (course + .5f) * Height; var second = (course & 1) == 1;
            if (bond == Bond.Pyramid)
            {
                for (var place = 0; place < 7 - course; place++) yield return (new((place + course * .5f) * .21f, y, 0f), Height, course);
                continue;
            }
            var closed = bond == Bond.ClosedByHalfBricks && second;
            var shift = closed ? .5f : second ? .25f : 0f;
            for (var place = 0; place < (closed ? 3 : 4); place++) yield return (new((place + shift) * Pitch, y, 0f), Length, course);
            if (!closed) continue;
            yield return (new(-.1005f, y, 0f), Length / 2f - .001f, course);
            yield return (new(3f * Pitch + .1005f, y, 0f), Length / 2f - .001f, course);
        }
    }

    private static float Sideways(Vector3 way) => MathF.Sqrt(way.X * way.X + way.Z * way.Z);
}
