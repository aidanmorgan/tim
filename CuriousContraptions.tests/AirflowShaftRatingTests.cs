using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using Google.FlatBuffers;

namespace CuriousContraptions.Tests;

/// <summary>A shaft-paid airflow source's ratings τ_max and P_shaft (Multi-Domain §4, Airflow source; ENGINE-ROW-KERNEL coordinator
/// ruling R2) through bundle admission, the compiler, the physics ABI, its candidate lock and the one wire schema, on the Fan package's
/// declared shaft power (`force` × 12 m/s) and rated shaft speed (6 rad/s). The shaft-paid jet's law is <c>ShaftPaidJetAllowanceTests</c>'.</summary>
public sealed class AirflowShaftRatingTests
{
    private static WorkshopConstruction Construction(FanIntegrationTests.Supply supply, float force) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("fan"), new(1), 0, 5, 0,
            0, 0, 0, 1, new([new(new("supply"), (float)supply), new(new("powered"), 1), new(new("force"), force),
                new(new("reach"), 5), new(new("width"), .85f)]))));

    // The Fan's shaft ratings compile from its force: P_shaft = force × 12 W and τ_max = P_shaft / 6 rad/s, and a store or electrical
    // input carries none (failure excluded: a shaft row bounded by a rating other than the declared one, or an electric or stored jet
    // reading a shaft rating). Shaft mode at 9 N: 108 W and 18 N·m; at 40 N: 480 W and 80 N·m; at 0 N: none. Electrical and
    // Self-contained modes at 9 N: none. Each survives the compiled scene's wire round trip and the ABI's admission unchanged.
    [Theory]
    [InlineData(FanIntegrationTests.Supply.Shaft, 9f, 18f, 108f)]
    [InlineData(FanIntegrationTests.Supply.Shaft, 40f, 80f, 480f)]
    [InlineData(FanIntegrationTests.Supply.Shaft, 0f, 0f, 0f)]
    [InlineData(FanIntegrationTests.Supply.Electrical, 9f, 0f, 0f)]
    [InlineData(FanIntegrationTests.Supply.SelfContained, 9f, 0f, 0f)]
    public void TheFansShaftRatingsCompileFromItsForceThroughWireAndAbi(FanIntegrationTests.Supply supply, float force, float torque,
        float power)
    {
        var scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(supply, force),
            new(101, 206), new(7));
        var input = Assert.Single(scene.Physics.AirflowSources.ToArray()).Input;
        Assert.Equal((torque, power), (input.ShaftTorque, input.ShaftPower));
        var builder = new FlatBufferBuilder(1024);
        builder.Finish(WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene).Value);
        var decoded = WorkshopWireFlatBuffers.DecodeCompiledScene(
            CuriousContraptions.Wire.CompiledSceneRecord.GetRootAsCompiledSceneRecord(new ByteBuffer(builder.SizedByteArray())));
        var wired = Assert.Single(decoded.Physics.AirflowSources.ToArray()).Input;
        Assert.Equal((torque, power), (wired.ShaftTorque, wired.ShaftPower));
        var world = PhysicsGpuAbi.Admission(scene.Physics, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        Assert.Equal((torque, power), PhysicsGpuAbi.ReadAirflowShaft(world, 0));
        _ = PhysicsGpuAbi.ReadAirflow(world);
    }

    // The ratings are declaration: a stepped candidate that changes either is refused, and the unchanged candidate is admitted
    // (failure excluded: a shaft rating rewritten mid-Run). A Shaft-mode Fan at 9 N stepped one tick; its candidate with τ_max or P_shaft
    // changed is refused as a changed airflow declaration.
    [Theory]
    [InlineData(PhysicsGpuAbi.AirflowShaftTorqueOffset)]
    [InlineData(PhysicsGpuAbi.AirflowShaftPowerOffset)]
    public void ASteppedCandidateCannotChangeAShaftRating(int field)
    {
        var physics = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            Construction(FanIntegrationTests.Supply.Shaft, 9f), new(101, 206), new(7)).Physics;
        var source = PhysicsGpuAbi.Admission(physics, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var layout = PhysicsGpuAbi.Layout(source);
        var candidate = new byte[source.Length];
        var engine = new WorkshopPhysicsEngine();
        var interactions = engine.Advance(source, candidate, new PhysicsTickInputs(SupplyRoutes.Enables(physics), SupplyRoutes.Open(physics))
        {
            DriveTarget = PhysicsGpuAbi.ReadDriveTargets(source).TargetSpeeds(), AirflowEnabled = [true], DriveStores = SupplyRoutes.NoStores(physics),
            TransmissionClosed = new bool[layout.MechanicalTransmissions], StorageRoutes = new bool[layout.ElectricalBindings]
        }, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var at = layout.AirflowSourceOffset(0) + field;
        BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(at), BinaryPrimitives.ReadSingleLittleEndian(candidate.AsSpan(at)) + 1f);
        Assert.Equal("Airflow declaration changed during simulation.", Assert.Throws<ArgumentException>(() =>
            PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), interactions, PhysicsInteractionSnapshot.Empty)).Message);
    }

    public enum ShaftDamage { ZeroRatedSpeed, NegativeRatedSpeed, NegativePower }

    // A package's shaft ratings leave the bundle only with a positive rated speed and a nonnegative power (failure excluded: τ_max
    // = P_shaft/ω_r divided by zero or negative, or a negative shaft power paying the jet). The Fan's coordinate input with ω_r = 0,
    // ω_r = −1 rad/s or P_shaft = −1 W is refused; the shipped declaration is admitted.
    [Theory]
    [InlineData(ShaftDamage.ZeroRatedSpeed)]
    [InlineData(ShaftDamage.NegativeRatedSpeed)]
    [InlineData(ShaftDamage.NegativePower)]
    public void APackageShaftRatingNeedsAPositiveRatedSpeedAndANonnegativePower(ShaftDamage damage)
    {
        var entry = TestBundle.Entry(new("fan"));
        Assert.Empty(BundleValidator.Validate([new("fan", entry)]));
        var source = Assert.Single(entry.Mechanical!.AirflowSources);
        var changed = source with
        {
            Inputs = source.Inputs.Select(input => input is CoordinateAirflowInput coordinate ? damage switch
            {
                ShaftDamage.ZeroRatedSpeed => coordinate with { RatedShaftSpeed = MechanicalValue.Fixed(0) },
                ShaftDamage.NegativeRatedSpeed => coordinate with { RatedShaftSpeed = MechanicalValue.Fixed(-1) },
                ShaftDamage.NegativePower => coordinate with { ShaftPower = MechanicalValue.Fixed(-1) },
                _ => throw new ArgumentOutOfRangeException(nameof(damage))
            } : input).ToArray()
        };
        Assert.NotEmpty(BundleValidator.Validate([new("invalid shaft rating", entry with
            { Mechanical = entry.Mechanical with { AirflowSources = [changed] } })]));
    }

    // A compiled work input carries finite, nonnegative shaft ratings, and only a coordinate input carries any (failure excluded: a
    // NaN, infinite or negative rating reaching the ABI, or a store input with a shaft rating). Refused with their typed reasons: τ_max
    // −1 and NaN, P_shaft −1, NaN and +∞; refused: a store input with τ_max 1; admitted: a coordinate input with τ_max 0 and P_shaft 0
    // and one with 18 and 108.
    [Fact]
    public void AWorkInputsShaftRatingsAreFiniteNonnegativeAndOnlyACoordinates()
    {
        var coordinate = new ContinuousWorkInput(ContinuousWorkInputKind.Coordinate, default, default, new(5), 1, true);
        coordinate.Validate();
        (coordinate with { ShaftTorque = 18f, ShaftPower = 108f }).Validate();
        foreach (var (invalid, reason) in new[]
        {
            (coordinate with { ShaftTorque = -1f }, AdmissionRefusal.NegativeShaftTorque),
            (coordinate with { ShaftTorque = float.NaN }, AdmissionRefusal.NonFiniteShaftTorque),
            (coordinate with { ShaftPower = -1f }, AdmissionRefusal.NegativeShaftPower),
            (coordinate with { ShaftPower = float.NaN }, AdmissionRefusal.NonFiniteShaftPower),
            (coordinate with { ShaftPower = float.PositiveInfinity }, AdmissionRefusal.NonFiniteShaftPower),
        })
            Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(invalid.Validate).Reason);
        Assert.Throws<ArgumentException>(new ContinuousWorkInput(ContinuousWorkInputKind.Store, new(3), default, default, 0, true)
            { ShaftTorque = 1f }.Validate);
    }

    private static AirflowSourceDeclaration ShaftSource(float force, float power, float torque, float shaftPower) =>
        new(new(1), new(1), new(1), System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitX, 5f, .5f, 1f, 12f, force, power, 1f, [],
            new ContinuousWorkInput(ContinuousWorkInputKind.Coordinate, default, default, new(5), 1, true)
                { ShaftTorque = torque, ShaftPower = shaftPower });

    // Coordinator ruling 5 (Multi-Domain §4, Airflow source): a shaft-paid source that can blow, positive force and power, is paid only
    // through its shaft-paid row bounded by min(τ_max, P_shaft/|ω|)·h, so a zero τ_max or P_shaft is refused with the typed reason
    // ShaftRatingsMissing (failure excluded: an admitted jet that can never be paid, or a refusal a caller can tell only by its message).
    // Refused: τ_max 0, and P_shaft 0, at 9 N and 108 W. Boundary: a source with zero force or zero power has no jet to pay, so zero
    // ratings are admitted. The control, the Fan's 18 N·m and 108 W admitted, is the shipped Fan's compile in
    // APackageShaftSourceWithAZeroShaftPowerIsRefusedAtSceneAdmission.
    [Theory]
    [InlineData(9f, 108f, 0f, 108f, true)]
    [InlineData(9f, 108f, 18f, 0f, true)]
    [InlineData(0f, 108f, 0f, 0f, false)]
    [InlineData(9f, 0f, 0f, 0f, false)]
    public void AShaftPaidSourceThatCanBlowNeedsBothShaftRatings(float force, float power, float torque, float shaftPower, bool refused)
    {
        var source = ShaftSource(force, power, torque, shaftPower);
        if (refused) Assert.Equal(AdmissionRefusal.ShaftRatingsMissing, Assert.Throws<AdmissionRefusedException>(source.Validate).Reason);
        else source.Validate();
    }

    // The package route reaches the same refusal: a Fan package whose shaft power expression evaluates to 0 W (the bundle admits a
    // nonnegative power) compiles a 9 N Shaft-mode Fan with τ_max = P_shaft = 0, which scene admission refuses with ShaftRatingsMissing;
    // the shipped declaration compiles (control).
    [Fact]
    public void APackageShaftSourceWithAZeroShaftPowerIsRefusedAtSceneAdmission()
    {
        var entry = TestBundle.Entry(new("fan"));
        var source = Assert.Single(entry.Mechanical!.AirflowSources);
        var unrated = source with
        {
            Inputs = source.Inputs.Select(input => input is CoordinateAirflowInput coordinate
                ? coordinate with { ShaftPower = MechanicalValue.Fixed(0) } : input).ToArray()
        };
        entry = entry with { Mechanical = entry.Mechanical with { AirflowSources = [unrated] } };
        Assert.Empty(BundleValidator.Validate([new("unrated shaft", entry)]));
        var construction = Construction(FanIntegrationTests.Supply.Shaft, 9f);
        _ = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(101, 206), new(7));
        using var physics = DeclaredPhysics.Scoped([entry]);
        Assert.Equal(AdmissionRefusal.ShaftRatingsMissing, Assert.Throws<AdmissionRefusedException>(() =>
            WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(101, 206), new(7))).Reason);
    }
}
