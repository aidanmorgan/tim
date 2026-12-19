using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The revolute drive's required maximum speed at admission (story ENGINE-ROW-KERNEL; Multi-Domain §1, drive request): a
/// non-catalogue revolute drive declares its rated speed v_max beside its target and torque, and admission refuses, with the
/// declaration's typed refusal, a maximum speed that is not finite, not above 0, above the 128 rad/s angular speed clamp or below the
/// drive's |target speed|, and admits each boundary: a maximum equal to |target| and 128 rad/s. Failure excluded: a drive whose rating
/// cannot pay for the speed it is told to reach, or one requesting no supply. The package side (a target bound to a parameter, rated at
/// the largest |target| it admits) is <c>BundleValidatorTests.HingeCapabilityValidatesTravelAndTheSuppliedDrive</c>; the wire record's
/// refusal is <c>CompiledSceneBoundaryTests.MalformedDriveRowsRefuseAtTheCommandBoundary</c>.</summary>
public sealed class RevoluteDriveAdmissionTests
{
    [Theory]
    [InlineData(6f, 6f, null)]
    [InlineData(-6f, 6f, null)]
    [InlineData(6f, 128f, null)]
    [InlineData(6f, 5.9999995f, AdmissionRefusal.DriveMaxSpeedBelowTarget)]
    [InlineData(-6f, 5.9999995f, AdmissionRefusal.DriveMaxSpeedBelowTarget)]
    [InlineData(0f, 0f, AdmissionRefusal.NonPositiveDriveMaxSpeed)]
    [InlineData(6f, -6f, AdmissionRefusal.NonPositiveDriveMaxSpeed)]
    [InlineData(6f, 128.00002f, AdmissionRefusal.DriveMaxSpeedAboveClamp)]
    [InlineData(6f, float.NaN, AdmissionRefusal.NonFiniteDriveMaxSpeed)]
    [InlineData(6f, float.PositiveInfinity, AdmissionRefusal.NonFiniteDriveMaxSpeed)]
    public void AdmissionRefusesAMaximumSpeedBelowTheTargetOrOutsideTheClampAndAdmitsItsBoundaries(float target, float maxSpeed,
        AdmissionRefusal? refusal)
    {
        // 128 rad/s, the angular speed clamp (Physics Core §7, Max Speeds), and 6 rad/s, each with its neighbouring f32.
        Assert.Equal((5.9999995f, 128.00002f), (MathF.BitDecrement(6f), MathF.BitIncrement(128f)));
        var scene = Rotor(target, maxSpeed);
        if (refusal is { } reason)
        {
            Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
            return;
        }
        var world = scene.Admit();
        Assert.Equal(maxSpeed, Assert.Single(world.Scene.RevoluteDrives.ToArray()).MaxSpeed);
        Assert.Equal(maxSpeed, PhysicsGpuAbi.ReadRevoluteDrive(world.Admitted, 0)!.Value.MaxSpeed);
    }

    // A committed target obeys the same rule as the declared one: a tick input's target above the drive's maximum speed is refused
    // before any step, and the maximum itself and its negation are committed (failure excluded: a run-time target the rating cannot
    // pay for, or a target accepted at the input and refused only after the step). A drive of target 3 rad/s rated 6 rad/s.
    [Theory]
    [InlineData(6f, true)]
    [InlineData(-6f, true)]
    [InlineData(6.0000005f, false)]
    [InlineData(-6.0000005f, false)]
    public void ATickInputsTargetAboveTheMaximumSpeedIsRefusedBeforeTheStep(float target, bool committed)
    {
        Assert.Equal(6.0000005f, MathF.BitIncrement(6f));
        var world = Rotor(3f, 6f).Admit();
        // Setup precondition: the rotor's one drive slot reaches its source.
        world.RequireClosedRoutes(HeldControls.None, 0);
        var engine = new WorkshopPhysicsEngine();
        var candidate = new byte[world.Admitted.Length];
        PhysicsInteractionSnapshot Step() => engine.Advance(world.Admitted, candidate,
            world.Inputs(world.Admitted, HeldControls.None) with { DriveTarget = [target] }, PhysicsInteractionSnapshot.Empty);
        if (!committed) { Assert.Equal(AdmissionRefusal.DriveMaxSpeedBelowTarget, Assert.Throws<AdmissionRefusedException>(Step).Reason); return; }
        _ = Step();
        Assert.Equal(target, PhysicsGpuAbi.ReadRevoluteDrive(candidate, 0)!.Value.TargetSpeed);
    }

    private static LawScene Rotor(float target, float maxSpeed)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticSphere(new(0f, 2f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench);
        var battery = scene.StaticBox(new(3f, 2f, 0f), new(.1f));
        var rotor = scene.Sphere(new(0f, 2f, 0f), .1f, 1f, LawMaterial.Bench, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        scene.Own(rotor, anchor);
        var joint = scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(joint, target, 2f, maxSpeed);
        scene.Consumer(anchor, scene.Source(battery), SupplyConsumer.Revolute(joint));
        return scene;
    }
}
