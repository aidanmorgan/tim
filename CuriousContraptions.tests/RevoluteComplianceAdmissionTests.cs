using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A Limited revolute's axial spring and damper at admission (story ENGINE-ROW-KERNEL; Physics Core §5.5,
/// <c>Declared(k, c, vTarget)</c>): the kernel solves them as a compliant row whose own mass is h·(h·k + c), so admission refuses, with
/// <see cref="AdmissionRefusal.CompliantMassNotFinitePositive"/>, one whose mass overflows f32 (k = c = float.MaxValue) or underflows to
/// zero (k = float.Epsilon with c = 0, or c = float.Epsilon with k = 0), which the solve would divide by; a damper alone and k = c = 0
/// (no row) are admitted (the controls; a representable spring with damping, k = 2 and c = 1 on a Limited hinge, is admitted and Run by
/// <c>DriveLedgerGrantTests.AStalledGrantBoundDrivePushesWithItsGrantTermAtEveryCadence</c>, and a spring alone, k = 10, by
/// <c>RowLawTests.ADeclaredSpringOscillatesAtThePeriodItsStiffnessGivesWithoutGainingAmplitude</c>). The prismatic caller's rows are
/// <c>PrismaticConstraintTests.ASpringOrDamperWhoseCompliantMassIsNotFiniteAndPositiveIsRefused</c>. Failure excluded: a hinge spring
/// that admission lets through and the kernel then divides by zero or infinity on.</summary>
public sealed class RevoluteComplianceAdmissionTests
{
    [Theory]
    [InlineData(float.MaxValue, float.MaxValue, false)]
    [InlineData(float.Epsilon, 0f, false)]
    [InlineData(0f, float.Epsilon, false)]
    [InlineData(0f, 4f, true)]
    [InlineData(0f, 0f, true)]
    public void AHingeSpringOrDamperWhoseCompliantMassIsNotFiniteAndPositiveIsRefused(float stiffness, float damping, bool admitted)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticSphere(new(0f, 2f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench);
        var arm = scene.Sphere(new(0f, 2f, 0f), .1f, 1f, LawMaterial.Bench, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        scene.Own(arm, anchor);
        scene.Revolute(anchor, arm, ConstraintFrame.Identity, ConstraintFrame.Identity, -1f, 1f, 0f, travel: RevoluteTravel.Limited,
            stiffness: stiffness, damping: damping);
        if (!admitted)
        {
            Assert.Equal(AdmissionRefusal.CompliantMassNotFinitePositive, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
            return;
        }
        var joint = Assert.Single(scene.Admit().Scene.Revolutes.ToArray());
        Assert.Equal((RevoluteTravel.Limited, stiffness, damping), (joint.Travel, joint.Stiffness, joint.Damping));
    }
}
