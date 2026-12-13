using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

public sealed class GuideResponseTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CompatibleCyclicGuidesShareMomentumWithoutLockingAxialMotion(bool redundant, bool reverse)
    {
        var scene = new LawScene(false);
        var a = scene.Box(new(-1, 5, 0), new(.1f), 1f, LawMaterial.Domino, velocity: new(3f, 1f, 0f), gravity: 0f);
        var b = scene.Box(new(0, 5, 0), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        var c = scene.Box(new(1, 5, 0), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        var pairs = new List<(GpuBodyId A, GpuBodyId B, float Arm)> { (a, b, .5f), (b, c, .5f) };
        if (redundant) pairs.Add((a, c, 1f));
        if (reverse) pairs.Reverse();
        foreach (var pair in pairs)
            scene.Prismatic(pair.A, pair.B, new(new(pair.Arm, 0, 0), Quaternion.Identity),
                new(new(-pair.Arm, 0, 0), Quaternion.Identity), -2f, 2f, 0f, 0f, ConnectedCollision.Disabled);
        var final = scene.Admit().Step(120);
        // Over one second, 2 cm excludes visible guide separation or tilt of these 20 cm boxes.
        const float clearance = .02f;
        var centre = (final[a].Position + final[b].Position + final[c].Position) / 3f;
        Assert.InRange(centre.X, 1f - clearance, 1f + clearance); // Initial X momentum is 3 kg m/s over 3 kg.
        foreach (var body in new[] { a, b, c })
        {
            var initialX = body == a ? -1f : body == b ? 0f : 1f;
            Assert.InRange(final[body].Position.X - initialX, 1f - clearance, 1f + clearance);
            Assert.InRange(final[body].Position.Z, -clearance, clearance);
            foreach (var x in new[] { -.1f, .1f })
            foreach (var y in new[] { -.1f, .1f })
            foreach (var z in new[] { -.1f, .1f })
            {
                var corner = new Vector3(x, y, z);
                Assert.True(Vector3.Distance(Vector3.Transform(corner, final[body].Rotation), corner) <= clearance,
                    "The locked orientations must not visibly tilt a guide corner over one second.");
            }
        }
        Assert.InRange(final[a].Position.Y, 6f - clearance, 6f + clearance);
        Assert.InRange(final[b].Position.Y, 5f - clearance, 5f + clearance);
        Assert.InRange(final[c].Position.Y, 5f - clearance, 5f + clearance);
    }

    [Fact]
    public void PositionalRecoveryNearTheSpeedCapPreservesSharedMomentum()
    {
        var scene = new LawScene(false);
        var a = scene.Box(new(0, 5, 0), new(.1f), 1f, LawMaterial.Domino, velocity: new(63f, 0, 0), gravity: 0f);
        var b = scene.Box(new(1, 5, 0), new(.1f), 1f, LawMaterial.Domino, velocity: new(63f, 0, 0), gravity: 0f);
        scene.Prismatic(a, b, ConstraintFrame.Identity, ConstraintFrame.Identity, -1f, 1f, 0f, 0f,
            ConnectedCollision.Disabled);
        var final = scene.Admit().Step(1);
        // Internal positional recovery may redistribute momentum, but must scale before the per-body cap clips it.
        // Equal masses retain 126 kg m/s and advance their centre by 63/120 m in this isolated mathematical fixture.
        Assert.InRange(final[a].Velocity.X + final[b].Velocity.X, 125.999f, 126.001f);
        Assert.InRange((final[a].Position.X + final[b].Position.X) * .5f, 1.0249f, 1.0251f);
        Assert.True(final[b].Position.X - final[a].Position.X < 1f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HingesAndTransmissionKeepTheirLawOnAMovingGuidedCarriage(bool connected)
    {
        var scene = new LawScene(false);
        var rail = scene.StaticBox(new(-2, 5, 0), new(.1f));
        var carriage = scene.Box(new(0, 5, 0), new(.2f), 2f, LawMaterial.Domino,
            velocity: new(0, .3f, 0), gravity: 0f);
        scene.Prismatic(rail, carriage, new(new(2, 0, 0), Quaternion.Identity), ConstraintFrame.Identity,
            -2f, 2f, 0f, 0f, ConnectedCollision.Disabled);
        var a = scene.Sphere(new(.6f, 5, 0), .15f, .5f, LawMaterial.Domino,
            new(0, .3f, 0), Vector3.Zero, 0f, 0f);
        var b = scene.Sphere(new(-.6f, 5, 0), .15f, .5f, LawMaterial.Domino,
            new(0, .3f, 0), Vector3.Zero, 0f, 0f);
        var first = scene.Revolute(carriage, a, new(new(.6f, 0, 0), Quaternion.Identity), ConstraintFrame.Identity,
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        var second = scene.Revolute(carriage, b, new(new(-.6f, 0, 0), Quaternion.Identity), ConstraintFrame.Identity,
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(first, 4f, 2f, 4f);
        if (connected) scene.Transmission(new(first), new(second), -1f);
        var final = scene.Admit().Step(240, supplied: true);
        // Existing 2% shaft-speed allowance distinguishes a transmitted reverse drive from the disconnected rotor.
        Assert.InRange(final[a].Angular.Z, 3.92f, 4.08f);
        Assert.InRange(final[b].Angular.Z, connected ? -4.08f : -.08f, connected ? -3.92f : .08f);
        Assert.InRange(final[carriage].Position.Y, 5.59f, 5.61f); // Preserve the carriage's free 0.6 m travel.
        Assert.InRange(final[carriage].Angular.Length(), 0f, .01f);
        Assert.InRange(Vector3.Distance(final[a].Position, final[carriage].Position + new Vector3(.6f, 0, 0)), 0f, .001f);
        Assert.InRange(Vector3.Distance(final[b].Position, final[carriage].Position + new Vector3(-.6f, 0, 0)), 0f, .001f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.1f)]
    public void RollingFrictionActsOnTheWholeGuidedMass(float rolling)
    {
        var (world, carrier, ball) = GuidedBall(.3f, new(1, 0, 0), new(0, 0, -5), 0f, rolling);
        var final = world.Step(240);
        if (rolling > 0f) Assert.InRange(MathF.Abs(final[ball].Velocity.X), 0f, .05f);
        else Assert.True(final[ball].Velocity.X > .8f, "Without rolling resistance the freely rolling guided mass must continue.");
        Assert.InRange(Vector3.Distance(final[carrier].Position, final[ball].Position), 0f, .001f);
        Assert.InRange(final[ball].Position.Y, .2995f, .3005f); // Actual passive support, unlike powered indentation.
    }

    [Fact]
    public void RestitutionReturnsTheGuidedMassWithoutCreatingEnergy()
    {
        var (world, carrier, ball) = GuidedBall(2f, Vector3.Zero, Vector3.Zero, .8f, 0f);
        var bounced = false;
        var apex = .3f;
        var final = world.Step(180, (_, state) =>
        {
            if (state[ball].Velocity.Y > 1f) bounced = true;
            if (bounced) apex = MathF.Max(apex, state[ball].Position.Y);
            var energy = .5f * 9.81f * (state[carrier].Position.Y + state[ball].Position.Y) +
                .25f * (state[carrier].Velocity.LengthSquared() + state[ball].Velocity.LengthSquared()) +
                .001f * state[carrier].Angular.LengthSquared() + .004f * state[ball].Angular.LengthSquared();
            Assert.True(energy <= 19.62f + .01f, "Contact must not create energy in either response-affected body.");
        });
        Assert.True(bounced);
        // e² times the1.7m drop gives a1.388m apex; this gameplay interval rejects absent or fully elastic bounce.
        Assert.InRange(apex, 1.2f, 1.55f);
        Assert.InRange(Vector3.Distance(final[carrier].Position, final[ball].Position), 0f, .001f);
    }

    private static (LawWorld World, GpuBodyId Carrier, GpuBodyId Ball) GuidedBall(float y, Vector3 velocity,
        Vector3 angular, float restitution, float rolling)
    {
        var source = new LawScene(false);
        source.StaticBox(Vector3.Zero, new(5f, .1f, 2f));
        var material = new LawMaterial(restitution, .1f, .5f, rolling);
        var carrier = source.Sphere(new(0, y, 0), .1f, .5f, material, velocity, angular, 0f, -9.81f);
        var ball = source.Sphere(new(0, y, 0), .2f, .5f, material, velocity, angular, 0f, -9.81f);
        var frame = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f));
        source.Prismatic(carrier, ball, frame, frame, -1f, 1f, 0f, 0f, ConnectedCollision.Disabled);
        // The smaller concentric collider is enclosed; only the outer sphere touches the floor.
        var world = source.Admit();
        return (world, carrier, ball);
    }
}
