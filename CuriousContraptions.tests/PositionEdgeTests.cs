using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Physics Core §7 Position: the world a body can be in reaches 64 m each way along every axis, and a body that arrives there is
/// held at that edge while the Run goes on. <see cref="Near"/> is what a player could see of a part so far away: 1 cm.</summary>
public sealed class PositionEdgeTests
{
    private const float Edge = 64f, Near = .01f, Throw = 5f;
    private static readonly LawMaterial Plain = LawMaterial.Domino;

    // The ordinary case: a Balloon with nothing above it reaches the edge half-way through a free Run. Defect: its position leaves the
    // world's range, the read refuses the tick and the whole machine stops.
    [Fact]
    public async Task ABalloonWithNothingAboveItLetsTheRunLastItsWholeLength()
    {
        await using var run = await PlayRun.Running(PlayRun.Part("balloon", 1, new(0, 4, 0)), PlayRun.Part("tennis", 2, new(3, 1, 0)));
        await run.Advance(30 * PlayRun.Hz - 1);
        Assert.InRange(run.Position(1).Y, Edge - Near, Edge);
        Assert.InRange(run.Position(2).Y, PlayRun.Bench, 1);
    }

    // A thrown body stays at each side of the world, keeps its motion along the other axes, and is drawn where it is: no picture shows it
    // outside, and none shows it going back. Defects: an axis or a side without the hold; a hold that stops the whole body; a drawn path
    // that overshoots and jumps back. A substep carries the body 10.4 mm and it arrives half-way through one, so a movement that is not
    // shortened is drawn 5 mm outside.
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, -1)]
    public void ABodyThrownOutOfTheWorldIsHeldAtItsEdge(float x, float y, float z)
    {
        const float start = Edge - 48.5f / 480f * Throw;
        var outward = new Vector3(x, y, z);
        var along = new Vector3(z, x, y);
        var scene = new LawScene(bench: false);
        var body = scene.Box(outward * start, new(.1f), 1f, Plain, velocity: outward * Throw + along, gravity: 0f);
        var drawn = start;
        var end = scene.Admit().Step(PlayRun.Hz, (tick, state) =>
        {
            Assert.InRange(Vector3.Dot(state[body].Position, outward), 0f, Edge);
            foreach (var next in Drawn(state, body, tick).Select(at => Vector3.Dot(at, outward)))
            {
                Assert.True(next >= drawn - .001f && next <= Edge + .001f, $"tick {tick}: drawn at {next} m after {drawn} m");
                drawn = next;
            }
        })[body];
        Assert.InRange(Vector3.Dot(end.Position, outward), Edge - Near, Edge);
        Assert.InRange(Vector3.Dot(end.Position, along), 1f - Near, 1f + Near);
        Assert.InRange(Vector3.Dot(end.Velocity, outward), -Near, Near);
    }

    // The edge keeps no motion for later. A ball thrown up against it falls from it as a ball let go there: a second later it is 4.9 m
    // lower. Defect: the upward speed is kept, and the ball hangs there until gravity has used it up.
    [Fact]
    public void ABallThrownUpAgainstTheEdgeFallsBackAsIfLetGoThere()
    {
        const float below = .1f, fall = .5f * 9.81f;
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(new(0, Edge - below, 0), .1f, 1f, Plain, new(0, Throw, 0), Vector3.Zero, 0f, LawScene.Gravity);
        var arrival = (int)MathF.Ceiling(below / Throw * PlayRun.Hz);
        var end = scene.Admit().Step(arrival + PlayRun.Hz)[ball];
        Assert.InRange(Edge - end.Position.Y, fall - .1f, fall + .1f);
    }

    // The bodies of one part stay one part at the edge. Defect: the first is held and the second pulls away from it or passes the edge.
    [Fact]
    public void AJointedPairStaysJoinedAtTheEdge()
    {
        var scene = new LawScene(bench: false);
        var first = scene.Box(new(Edge - .5f, 0, 0), new(.1f), 1f, Plain, velocity: new(Throw, 0, 0), gravity: 0f);
        var second = scene.Box(new(Edge - 1.5f, 0, 0), new(.1f), 1f, Plain, velocity: new(Throw, 0, 0), gravity: 0f);
        scene.Revolute(first, second, new(new(-.5f, 0, 0), Quaternion.Identity), new(new(.5f, 0, 0), Quaternion.Identity), -1f, 1f, 0f);
        var end = scene.Admit().Step(2 * PlayRun.Hz, (tick, state) =>
        {
            Assert.InRange(state[first].Position.X, 0f, Edge);
            Assert.InRange(state[second].Position.X, 0f, Edge);
        });
        var (a, b) = (end[first], end[second]);
        var hinge = a.Position + Vector3.Transform(new(-.5f, 0, 0), a.Rotation);
        Assert.InRange(Vector3.Distance(hinge, b.Position + Vector3.Transform(new(.5f, 0, 0), b.Rotation)), 0f, Near);
    }

    // A body that another pushes against the edge is held too. Defect: a hold that only free flight meets.
    [Fact]
    public void ABodyKnockedAgainstTheEdgeIsHeldAndNotEntered()
    {
        var scene = new LawScene(bench: false);
        var resting = scene.Sphere(new(Edge - .05f, 0, 0), .2f, 1f, Plain, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var striking = scene.Sphere(new(Edge - 1f, 0, 0), .2f, 1f, Plain, new(Throw, 0, 0), Vector3.Zero, 0f, 0f);
        var end = scene.Admit().Step(PlayRun.Hz, (_, state) => Assert.InRange(state[resting].Position.X, 0f, Edge));
        Assert.InRange(end[resting].Position.X, Edge - Near, Edge);
        Assert.InRange(end[resting].Position.X - end[striking].Position.X, .4f - Near, Edge);
    }

    // Control: a body that stays 1 cm inside the edge flies as anywhere else. Defect: a hold that begins early.
    [Fact]
    public void ABodyJustInsideTheEdgeFliesFreely()
    {
        var scene = new LawScene(bench: false);
        var body = scene.Box(new(Edge - .01f, 0, 0), new(.1f), 1f, Plain, velocity: new(-1f, Throw, 0), gravity: 0f);
        var end = scene.Admit().Step(PlayRun.Hz)[body];
        Assert.InRange(end.Position.X, Edge - 1.01f - Near, Edge - 1.01f + Near);
        Assert.InRange(end.Position.Y, Throw - Near, Throw + Near);
    }

    // What leaves the machine comes to rest at the edge, whichever side it arrives at: a ball that a load of 1 g presses there, sliding at
    // 2 m/s and spinning at 10 rad/s about the outward axis, slides 2 m/s · 0.5 s = 1 m and sleeps within the 8 s that 12 s after a fall of
    // 3.6 s leave. Defect: nothing out there stops it, so it slides 16 m, spins and is worked on until the Run ends. A fade that takes away
    // the motion at once slides it 0 m.
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, -1)]
    public void ASpinningBodySlidesToRestAtTheEdgeOfTheWorld(float x, float y, float z)
    {
        const float slide = 2f, spin = 10f;
        var outward = new Vector3(x, y, z);
        var along = new Vector3(z, x, y);
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(outward * Edge, .1f, 1f, Plain, along * slide, outward * spin, 0f, 0f);
        scene.Pull(ball, outward * 9.81f);
        var end = scene.Admit().Step(8 * PlayRun.Hz);
        Assert.True(end.Asleep(ball), $"the ball still moves at {end[ball].Speed} m/s and spins at {end[ball].Angular.Length()} rad/s");
        Assert.InRange(Vector3.Dot(end[ball].Position, along), .5f, 1.5f);
    }

    // Control: the same ball that the edge does not hold, because it is a metre inside or because its load draws it inwards, keeps its
    // speed and spin. Defect: a brake that acts everywhere, or on whatever stands on the edge; it would leave e⁻² of both after a second.
    [Theory]
    [InlineData(Edge - 1f, 0f)]
    [InlineData(Edge, -.5f)]
    public void ABodyThatTheEdgeDoesNotHoldKeepsItsMotion(float height, float load)
    {
        const float slide = 2f, spin = 10f;
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(new(0, height, 0), .1f, 1f, Plain, new(slide, 0, 0), new(0, spin, 0), 0f, load);
        var end = scene.Admit().Step(PlayRun.Hz)[ball];
        Assert.InRange(end.Velocity.X, .9f * slide, 1.1f * slide);
        Assert.InRange(end.Angular.Y, .9f * spin, 1.1f * spin);
    }

    /// <summary>Where the body is drawn just before the end of each of the tick's substeps.</summary>
    private static Vector3[] Drawn(LawState state, GpuBodyId body, int tick)
    {
        var layout = PhysicsGpuAbi.Layout(state.World);
        var bodies = PhysicsGpuAbi.ReadDynamicBodies(state.World);
        var place = Enumerable.Range(0, bodies.Count).Single(index => bodies[index].Body.Id == body);
        var motion = PhysicsMotionRead.Decode(state.World.AsSpan(layout.MotionOffset, layout.MotionBytes), bodies, new((ulong)tick));
        return [.. Enumerable.Range((int)motion.FirstOrdinal + 1, (int)motion.Substeps).Select(end =>
        {
            Assert.True(motion.TrySample(place, body, new((ulong)end, -1f), out var pose), $"tick {tick}: the motion record has no sample before {end}");
            return new Vector3((pose.Cell.X + pose.Local.X) / 16f, (pose.Cell.Y + pose.Local.Y) / 16f, (pose.Cell.Z + pose.Local.Z) / 16f);
        })];
    }
}
