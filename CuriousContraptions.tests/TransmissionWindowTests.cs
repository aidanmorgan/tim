using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The transmissions' committed work (story ENGINE-ROW-KERNEL, the switch's L8 commits; Physics Core §4 step 8): each ratio
/// row's committed impulse joins its transmission's work window in the transmission's own normalization, so the committed work is the
/// work the coupling did on its driven coordinate, read on the committed world.</summary>
public sealed class TransmissionWindowTests(ITestOutputHelper output)
{
    /// <summary>The cubes' moment of inertia about their hinge axis, 1 kg × (0.2 m)² ÷ 6.</summary>
    private const float Inertia = 1f / 150f;

    // The committed work is the energy the coupling transferred (failure excluded: a window impulse read in the row's normalization
    // instead of the transmission's, which credits |ratio| times too much or too little work, a window left empty, whose close credits
    // nothing, or one credited again once the coupling carries nothing). Two 1 kg cubes (half-extent 0.1 m) on frictionless continuous
    // hinges about z to their own static anchors, coupled by a bilateral transmission of <paramref name="ratio"/> from the first to the
    // second, with no gravity; the first spins at 6 rad/s and the second is at rest. Only the coupling turns the driven cube, so at every
    // tick of 0.05 s the transmission's committed work equals the driven cube's kinetic energy within 10 %; once the pair turns locked
    // nothing loads the coupling, so the work stays within 10 % of its first tick's. The nearest normalization error, ratio −2 read at 1,
    // is a factor 2 away. Ratio 3 (normalization 3) and −2 (normalization 2, the driven cube turning backward).
    [Theory]
    [InlineData(3f)]
    [InlineData(-2f)]
    public void TheCommittedWorkIsTheEnergyTheCouplingTransferred(float ratio)
    {
        var scene = new LawScene(bench: false);
        var anchorA = scene.StaticSphere(new(-1f, 1f, 0f), .05f, Quaternion.Identity, LawMaterial.Domino);
        var anchorB = scene.StaticSphere(new(1f, 1f, 0f), .05f, Quaternion.Identity, LawMaterial.Domino);
        var driving = scene.Box(new(-1f, 1f, 0f), new(.1f), 1f, LawMaterial.Domino, angular: new(0f, 0f, 6f), gravity: 0f);
        var driven = scene.Box(new(1f, 1f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        scene.Own(driving, anchorA); scene.Own(driven, anchorB);
        var a = scene.Revolute(anchorA, driving, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        var b = scene.Revolute(anchorB, driven, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.Transmission(new(a), new(b), ratio);
        var world = scene.Admit();
        var readings = new List<(float Work, float Energy)>();
        world.Step(6, (_, state) => readings.Add((PhysicsGpuAbi.ReadMechanicalTransmissionState(state.World, 0).Work,
            .5f * Inertia * state[driven].Angular.LengthSquared())));
        output.WriteLine($"ratio {ratio}: " + string.Join("; ", readings.Select(r => $"work {r.Work:E4} J, driven {r.Energy:E4} J")));
        Assert.True(readings[0].Energy > 1e-3f, $"precondition: the coupling turned the driven cube to only {readings[0].Energy:E3} J");
        foreach (var (work, energy) in readings)
            Assert.True(MathF.Abs(work - energy) <= .1f * energy, $"the coupling's committed work is {work:E4} J; it gave the driven cube {energy:E4} J");
        Assert.True(MathF.Abs(readings[^1].Work - readings[0].Work) <= .1f * readings[0].Work,
            $"the committed work moved from {readings[0].Work:E4} J to {readings[^1].Work:E4} J while the coupling carried nothing");
    }
}
