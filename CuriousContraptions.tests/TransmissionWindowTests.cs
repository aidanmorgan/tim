using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The transmissions' window impulse from their ratio rows (story ENGINE-ROW-KERNEL, the switch's L8 commits; Physics Core §4
/// step 8): each ratio row's committed impulse joins its transmission's open work window in the transmission's own normalization
/// (<see cref="CouplingRowAssembly.AccumulateWindows"/>), so the window's close credits the work the coupling did on its driven
/// coordinate. On a compiled world stepped by the production engine and read through the solver kernel test interface, and on built
/// rows for the negated non-positive-velocity row.</summary>
public sealed class TransmissionWindowTests
{
    /// <summary>Two 1 kg cubes (half-extent 0.1 m, isotropic inertia 1/150 kg·m²) on frictionless continuous hinges about z to their own
    /// static anchors, coupled by a bilateral transmission of <paramref name="ratio"/> from the first to the second, with no gravity;
    /// the first spins at 6 rad/s and the second is at rest. The production tick's first substep solves the coupling and the second
    /// substep's start closes its window (<see cref="RowCapture.Of"/>); returns, read at the second substep's assembly, the
    /// transmission's credited window work and the driven cube's kinetic energy after the first substep.</summary>
    private static (float Credited, float Gained) Couple(float ratio)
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
        float credited = float.NaN, gained = float.NaN;
        RowCapture.Of(world.Admitted, world.Inputs(world.Admitted, world.Held(false)), inspect: (substep, engine) =>
        {
            if (substep != 1) return;
            var transmission = engine.CapturedSources.Transmissions[0];
            var rotor = transmission.Driven.B;
            (credited, gained) = (transmission.StepWork, .5f * rotor.AngularVelocity.LengthSquared() / rotor.InvI.X);
        });
        return (credited, gained);
    }

    // The window credits the coupling's work on its driven coordinate, the energy it transferred (failure excluded: a window impulse
    // read in the row's normalization instead of the transmission's, which credits |ratio| times too much or too little work once the
    // replaced solver no longer accumulates it, or a window left empty, whose close credits nothing). The driven cube starts at rest and only the coupling turns it
    // (frictionless hinges, no gravity), so the work credited at the window's start and end rates is its kinetic energy after the
    // substep, within 0.1 % (f32 rounding of the rotated axes): ratio 1 (normalization 1), ratio 3 (normalization 3) and ratio −2
    // (normalization 2, the driven cube turning backward).
    [Theory]
    [InlineData(1f)]
    [InlineData(3f)]
    [InlineData(-2f)]
    public void TheWindowCreditsTheEnergyTheCouplingTransferred(float ratio)
    {
        var (credited, gained) = Couple(ratio);
        Assert.True(gained > 1e-3f, $"the driven cube gained {gained} J");
        Assert.Equal(gained, credited, gained * 1e-3f);
    }

    /// <summary>A transmission of kind <paramref name="kind"/> in L1 slot 0 and a built table holding its ratio row (impulse
    /// <paramref name="impulse"/>) and an unrelated equality row (impulse 5 N·s).</summary>
    private static SimMechanicalTransmission Accumulate(TransmissionConstraintKind kind, float impulse)
    {
        var transmission = new SimMechanicalTransmission { ConstraintKind = kind };
        var table = new RowTable();
        table.Add(new(RowFamily.RatioRow, RowSourceTable.Couplings, 0, 0, 0, 0), new(RowSourceTable.Couplings, 0, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax);
        table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, 0, 0, 0, 0), new(RowSourceTable.Joints, 0, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax);
        CouplingRowAssembly.AccumulateWindows(table, [impulse, 5f], [transmission]);
        return transmission;
    }

    // L4 negates a non-positive-velocity coupling's row so its impulse is nonnegative; the window holds the un-negated row's impulse
    // (failure excluded: a retained transmission credited work of the wrong sign, or another row's impulse in the window). A ratio row's
    // committed 0.3 N·s joins a bilateral transmission's window as 0.3 N·s and a non-positive-velocity one's as −0.3 N·s; the equality
    // row's impulse joins neither. Boundary: a ratio row that carried nothing leaves the window empty, and its close credits nothing.
    [Theory]
    [InlineData(TransmissionConstraintKind.Bilateral, .3f, .3f)]
    [InlineData(TransmissionConstraintKind.NonPositiveVelocity, .3f, -.3f)]
    [InlineData(TransmissionConstraintKind.Bilateral, 0f, 0f)]
    public void ARatioRowsImpulseJoinsItsTransmissionsWindowInItsOwnSign(TransmissionConstraintKind kind, float impulse, float window)
    {
        var transmission = Accumulate(kind, impulse);
        Assert.Equal(window, transmission.WindowImpulse);
        if (window != 0f) return;
        transmission.CloseWorkWindow();
        Assert.Equal((0f, 0f), (transmission.StepWork, transmission.StepPositive));
    }
}
