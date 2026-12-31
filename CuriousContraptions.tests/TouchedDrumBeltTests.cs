using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>What friction makes of the load that two holds of one body put on each other (Physics Core §8, Solver Annex, termination).
/// A ball rides a level belt that coasts on its drum, as in <c>ConveyorTests.MidRunPowerCut</c>. The drum's hinge holds it, and a
/// static block that its rim touches holds it a second time, so the two may load each other through the drum; whatever load the solve
/// invents there brakes the drum, and through the belt the ball.</summary>
public sealed class TouchedDrumBeltTests(ITestOutputHelper output)
{
    private const float G = 9.81f, Radius = .34f, Drag = .04f, Rolling = .035f, DrumRadius = .16f, DrumInertia = .0289f, Bearing = .07f,
        Travel = .6666667f, BeltHalf = 8f, BeltTop = .12f, StartSpeed = 1.25f, StartSpin = 5f;
    /// <summary>The overlap at which a contact row asks for no speed at all (Physics Core §5.5, contact normal).</summary>
    private const float Touching = 2e-4f;

    private readonly record struct Sample(LawBody Ball, LawBody Drum, double Energy);

    /// <summary>The coupled law of ConveyorTests.MidRunPowerCut for a ball of <paramref name="mass"/>: how the ball's speed and the
    /// drum's spin change at ball speed <paramref name="v"/>.</summary>
    private static (float Ball, float Drum) Law(float mass, float rolling, float v)
    {
        var k = .4f * Travel * Travel * mass / DrumInertia;
        var ball = (-.4f * Travel * Bearing / DrumInertia + rolling * G - Drag * v * (1f + k)) / (1.4f + k);
        return (ball, -(Bearing + Travel * mass * (ball + Drag * v)) / DrumInertia);
    }

    /// <summary>The coasting belt for <paramref name="seconds"/>, beside its block or without one. The drum's rim is off its axis by
    /// <paramref name="offCentre"/>, so while the drum turns the block asks for up to spin × offCentre and the hinge for none.</summary>
    private static (List<Sample> Samples, float Tick) Coast(float mass, float? offCentre, SimulationCadence cadence, float seconds)
    {
        var scene = new LawScene(bench: false);
        var grip = new LawMaterial(0f, .1f, .3f, 0f);
        var up = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var carrier = scene.StaticBox(new(0f, 0f, 0f), new(BeltTop, BeltHalf, .6f), up, grip);
        var ball = scene.Sphere(new(-BeltHalf + 1f, BeltTop + Radius, 0f), Radius, mass, grip with { Rolling = Rolling },
            new(StartSpeed, 0f, 0f), new(0f, 0f, (Travel * StartSpin - StartSpeed) / Radius), Drag, LawScene.Gravity);
        // A cylinder's axis is its local y; the drum turns about world z.
        var level = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        var drumAt = new Vector3(0f, -2f, 0f);
        var centre = new Vector3(0f, 0f, offCentre ?? 0f);
        var drum = scene.Cylinder(drumAt - Vector3.Transform(centre, level), DrumRadius, .65f, .5f, grip, level, angular: new(0f, 0f, StartSpin));
        scene.DeclareMassFrame(drum, new(.0736f, DrumInertia, .0736f), centre);
        var shaft = scene.Revolute(carrier, drum, new(Vector3.Transform(drumAt, Quaternion.Conjugate(up)), Quaternion.Conjugate(up)),
            new(centre, Quaternion.Conjugate(level)), -MathF.PI, MathF.PI, Bearing, travel: RevoluteTravel.Continuous);
        scene.DrivenSurface(carrier, shaft, -Vector3.UnitY, Travel);
        if (offCentre is not null) scene.StaticBox(drumAt - new Vector3(DrumRadius + .25f - 1.5f * Touching, 0f, 0f), new(.25f), material: grip);
        var world = scene.Admit(cadence);
        var samples = new List<Sample>();
        world.Step((int)(seconds * world.TicksPerSecond), (_, state) =>
        {
            LawBody b = state[ball], d = state[drum];
            samples.Add(new(b, d, .5 * mass * b.Speed * b.Speed + .2 * mass * Radius * Radius * b.Spin * b.Spin + mass * G * (double)b.Position.Y +
                .25 * d.Speed * d.Speed + .5 * DrumInertia * d.Spin * d.Spin + .5 * G * d.Position.Y));
        });
        return (samples, 1f / world.TicksPerSecond);
    }

    // Not covered: a drum 50 or 100 µm off centre. Two holds that disagree by that much still brake the drum, and did before a contact
    // could take another's place without a new factor; the deferred work names it ("A drum held twice, 50 µm off its axis").
    [Theory]
    [InlineData(.05f)]
    [InlineData(1f)]
    [InlineData(5f)]
    public void ADrumHeldTwiceSlowsTheBallNoMoreThanItsBearingDoes(float mass)
    {
        foreach (var cadence in new[] { SimulationCadence.Hz120, SimulationCadence.Hz240 })
            foreach (var beyond in new float?[] { null, 0f, 1e-7f, 3e-7f, 1e-6f, 2e-6f, 3e-6f, 5e-6f, 1e-5f, 2e-5f })
            {
                var (samples, tick) = Coast(mass, beyond, cadence, 2f);
                var window = (int)(.25f / tick);
                float worstBall = 0f, worstDrum = 0f;
                var windows = 0;
                for (var a = 0; a + window < samples.Count && MathF.Abs(samples[a + window].Drum.Angular.Z) > .05f && samples[a + window].Ball.Angular.Z > 0f; a += window)
                {
                    windows++;
                    var b = a + window;
                    var mean = .5f * (samples[a].Ball.Velocity.X + samples[b].Ball.Velocity.X);
                    var (law, other) = (Law(mass, Rolling, mean), Law(mass, Rolling / 2f, mean));
                    var ball = (samples[b].Ball.Velocity.X - samples[a].Ball.Velocity.X) / .25f;
                    var drum = (samples[b].Drum.Angular.Z - samples[a].Drum.Angular.Z) / .25f;
                    float x = (ball - law.Ball) / (MathF.Abs(other.Ball - law.Ball) / 2f), y = (drum - law.Drum) / (MathF.Abs(other.Drum - law.Drum) / 2f);
                    if (MathF.Abs(x) > MathF.Abs(worstBall)) worstBall = x;
                    if (MathF.Abs(y) > MathF.Abs(worstDrum)) worstDrum = y;
                }
                output.WriteLine($"SCAN {mass} kg {cadence} {beyond}: ball {worstBall:F3} drum {worstDrum:F3}; moved {(samples[^1].Drum.Position - samples[0].Drum.Position).Length():E1} spin {samples[^1].Drum.Angular.Z:F3} v {samples[^1].Ball.Velocity.X:F3}");
                var at = beyond is { } offCentre ? $"{mass} kg at {cadence}, drum {offCentre} m off centre" : $"{mass} kg at {cadence}, no block";
                Assert.True(windows >= 4, $"{at}: the drum stopped after {windows} quarter seconds; its bearing alone takes 2 s");
                Assert.True(MathF.Abs(worstBall) < 1f,
                    $"{at}: the ball's slowing is {worstBall:F2} of half the gap to a ball with half the rolling resistance; a false load at the drum gave 6 to 25");
            }
    }
}
