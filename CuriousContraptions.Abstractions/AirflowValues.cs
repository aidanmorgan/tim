using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

public readonly record struct LocalAirflowSourceId(uint Value);
public readonly record struct LocalAirflowReceiverId(uint Value);
public readonly record struct AirflowSourceId(ulong Value);
public readonly record struct AirflowReceiverId(ulong Value);

public enum AirflowSampling : byte { LocalPosition, ColliderNormalized }
public enum ContinuousWorkInputKind : byte { Store, Electrical, Coordinate }
public enum AirflowAvailability : byte { Unavailable, Available }

/// <summary>A bounded selection by one declared choice parameter; values are its canonical option indices.</summary>
public readonly record struct ChoicePredicate(ParameterId Parameter, int Option);

public readonly record struct AirflowEnableDescriptor(ParameterId InitialState, SignalNodeId Latch);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Input")]
[JsonDerivedType(typeof(StoredAirflowInput), "Store")]
[JsonDerivedType(typeof(ElectricalAirflowInput), "Electrical")]
[JsonDerivedType(typeof(CoordinateAirflowInput), "Coordinate")]
public abstract record AirflowInputDescriptor(ChoicePredicate? Selection)
{
    [JsonRequired]
    public AirflowEnableDescriptor? Enable { get; init; }

    /// <summary>The continuous-work input kind this descriptor declares; a descriptor type outside the three below declares none.</summary>
    private protected virtual ContinuousWorkInputKind? DeclaredKind => null;

    /// <summary>The declared input kind, for the input route tables; false for a descriptor type that declares none.</summary>
    public bool TryGetKind(out ContinuousWorkInputKind kind)
    {
        kind = DeclaredKind.GetValueOrDefault();
        return DeclaredKind.HasValue;
    }
}
public sealed record StoredAirflowInput(ChoicePredicate? Selection, LocalEnergyStoreId Store) : AirflowInputDescriptor(Selection)
{
    private protected override ContinuousWorkInputKind? DeclaredKind => ContinuousWorkInputKind.Store;
}
public sealed record ElectricalAirflowInput(ChoicePredicate? Selection, LocalSupplyNodeId Consumer) : AirflowInputDescriptor(Selection)
{
    private protected override ContinuousWorkInputKind? DeclaredKind => ContinuousWorkInputKind.Electrical;
}
/// <summary>A shaft-paid input (Multi-Domain §4, Airflow source): the revolute coordinate that pays the jet, its sense, its exact
/// mechanical port, its shaft power rating P_shaft (W) and its rated shaft speed ω_r (rad/s, positive); the resisting row on the shaft
/// is bounded by min(τ_max, P_shaft/|ω|)·h with τ_max = P_shaft/ω_r, so the shaft delivers P_shaft from ω_r up.</summary>
public sealed record CoordinateAirflowInput(ChoicePredicate? Selection, CoordinateReference Coordinate, PortId Port,
    float Sense, MechanicalValue ShaftPower, MechanicalValue RatedShaftSpeed) : AirflowInputDescriptor(Selection)
{
    private protected override ContinuousWorkInputKind? DeclaredKind => ContinuousWorkInputKind.Coordinate;
}

/// <summary>One distributed receiver sample. The weight is dimensionless; position uses the declared sampling frame.</summary>
public readonly record struct AirflowSample(Vector3 Position, float Weight);

/// <summary>Package-owned jet shape and finite work inputs. Origin/radii/reach are metres, flow m/s, force N and power W. The jet leaves the
/// origin with <see cref="OutletRadius"/>, the opening the artwork shows, and its radius changes evenly to
/// <see cref="TerminalRadius"/> at the reach.</summary>
public sealed record AirflowSourceDescriptor(LocalAirflowSourceId Id, PackageBodyIndex Frame, Vector3 Origin,
    Vector3 Axis, MechanicalValue Reach, MechanicalValue OutletRadius, MechanicalValue TerminalRadius, MechanicalValue FlowSpeed,
    MechanicalValue MaximumForce, MechanicalValue MaximumPower, IReadOnlyList<LocalColliderReference> InternalOccluders,
    IReadOnlyList<AirflowInputDescriptor> Inputs);

public sealed record AirflowReceiverDescriptor(LocalAirflowReceiverId Id, LocalColliderReference Collider,
    AirflowSampling Sampling, IReadOnlyList<AirflowSample> Samples);

/// <summary>Resolved work input; precisely one typed identity is populated. Connectedness is compiled from the exact input port. A
/// coordinate input carries its shaft ratings, τ_max = <see cref="ShaftTorque"/> (N·m) and P_shaft = <see cref="ShaftPower"/> (W), both
/// finite and nonnegative; every other input carries zero for both.</summary>
public readonly record struct ContinuousWorkInput(ContinuousWorkInputKind Kind, EnergyStoreId Store,
    SupplyNodeId Electrical, RevoluteConstraintId Coordinate, float Sense, bool Connected)
{
    public float ShaftTorque { get; init; }
    public float ShaftPower { get; init; }

    public void Validate()
    {
        if (!float.IsFinite(ShaftTorque)) throw new AdmissionRefusedException(AdmissionRefusal.NonFiniteShaftTorque);
        if (ShaftTorque < 0f) throw new AdmissionRefusedException(AdmissionRefusal.NegativeShaftTorque);
        if (!float.IsFinite(ShaftPower)) throw new AdmissionRefusedException(AdmissionRefusal.NonFiniteShaftPower);
        if (ShaftPower < 0f) throw new AdmissionRefusedException(AdmissionRefusal.NegativeShaftPower);
        if (!ContinuousWorkInputs.CarriesShaftRating(Kind) && (ShaftTorque != 0f || ShaftPower != 0f))
            throw new ArgumentException("Invalid continuous-work shaft rating.");
        if (!ContinuousWorkInputs.TryGet(Kind, out var route) || !route.Valid(this))
            throw new ArgumentException("Invalid exact continuous-work input.");
    }
}

public sealed record AirflowSourceDeclaration(AirflowSourceId Id, GpuBodyId Owner, GpuBodyId Frame,
    Vector3 Origin, Vector3 Axis, float Reach, float OutletRadius, float TerminalRadius, float FlowSpeed, float MaximumForce,
    float MaximumPower, float PressureScale, ImmutableArray<GpuColliderId> InternalOccluders,
    ContinuousWorkInput Input, bool InitiallyEnabled = true, ActivationNodeId? Enable = null)
{
    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || Frame.Value == 0 || InternalOccluders.IsDefault)
            throw new ArgumentException("Invalid airflow identity or missing exclusions.");
        AirflowValidation.Vector(Origin);
        AirflowValidation.Vector(Axis);
        if (MathF.Abs(Axis.LengthSquared() - 1f) > 1e-5f)
            throw new ArgumentException("Airflow axis must be normalized.");
        AirflowValidation.Positive(Reach);
        AirflowValidation.Positive(OutletRadius);
        AirflowValidation.Positive(TerminalRadius);
        AirflowValidation.Nonnegative(FlowSpeed);
        AirflowValidation.Nonnegative(MaximumForce);
        AirflowValidation.Nonnegative(MaximumPower);
        if (PressureScale != 0 && PressureScale != 1)
            throw new ArgumentException("Unsupported atmosphere pressure scale.");
        var seen = new HashSet<GpuColliderId>();
        foreach (var collider in InternalOccluders)
            if (collider.Value == 0 || !seen.Add(collider))
                throw new ArgumentException("Invalid or duplicate internal occluder.");
        Input.Validate();
        // Multi-Domain §4, Airflow source: a shaft-paid source that can blow (positive force and power) is paid only through its
        // shaft-paid row, bounded by min(τ_max, P_shaft/|ω|)·h; a zero rating bounds that row at 0, so the jet could never be paid.
        if (ContinuousWorkInputs.CarriesShaftRating(Input.Kind) && MaximumForce > 0f && MaximumPower > 0f &&
            (Input.ShaftTorque == 0f || Input.ShaftPower == 0f))
            throw new AdmissionRefusedException(AdmissionRefusal.ShaftRatingsMissing);
        if (Enable is { Value: 0 }) throw new ArgumentException("Invalid airflow enable identity.");
    }
}

public sealed record AirflowReceiverDeclaration(AirflowReceiverId Id, GpuBodyId Owner, GpuColliderId Collider,
    AirflowSampling Sampling, ImmutableArray<AirflowSample> Samples)
{
    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || Collider.Value == 0 || !ClosedSet.IsDefined(Sampling) || Samples.IsDefaultOrEmpty)
            throw new ArgumentException("Invalid airflow receiver.");
        AirflowSampleValidation.Validate(Samples);
    }
}

public readonly record struct AirflowSourceRead(AirflowSourceId Id, GpuBodyId Owner, ContinuousWorkInputKind Input,
    AirflowAvailability Availability, float FlowSpeed, float TransferPower, Joules Work, Joules JetLoss, Joules CommitWork, Joules CommitLoss)
{
    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || !ClosedSet.IsDefined(Input) || !ClosedSet.IsDefined(Availability))
            throw new ArgumentException("Invalid airflow observation.");
        AirflowValidation.Nonnegative(FlowSpeed);
        AirflowValidation.Nonnegative(TransferPower);
        Work.Validate(float.MaxValue);
        JetLoss.Validate(float.MaxValue);
        CommitWork.Validate(float.MaxValue);
        CommitLoss.Validate(float.MaxValue);
        if (Availability == AirflowAvailability.Unavailable && FlowSpeed != 0)
            throw new ArgumentException("Unavailable airflow cannot report flow.");
    }

    /// <summary>Whether the observation lies within its source's ratings, the one rule of the engine's and the page's read checks: it
    /// flows at the rated speed and transfers at most the rated power, or it does not flow and transfers nothing.</summary>
    public bool WithinRatings(float flowSpeed, float maximumPower) =>
        (FlowSpeed == 0f ? TransferPower == 0f : FlowSpeed == flowSpeed) && TransferPower <= maximumPower;
}

public static class AirflowSampleValidation
{
    public static void Validate(ImmutableArray<AirflowSample> samples)
    {
        if (samples.IsDefaultOrEmpty) throw new ArgumentException("Missing airflow samples.");
        var sum = 0f;
        foreach (var sample in samples)
        {
            AirflowValidation.Vector(sample.Position);
            AirflowValidation.Positive(sample.Weight);
            sum += sample.Weight;
        }
        // Admission arithmetic for dimensionless normalized weights, not a scene-motion tolerance.
        if (!float.IsFinite(sum) || MathF.Abs(sum - 1f) > 1e-5f)
            throw new ArgumentException("Airflow sample weights must sum to one.");
    }

}

internal static class AirflowValidation
{
    public static void Nonnegative(float value)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentException("Expected finite nonnegative airflow quantity.");
    }

    public static void Positive(float value)
    {
        if (!float.IsFinite(value) || value <= 0) throw new ArgumentException("Expected finite positive airflow quantity.");
    }

    public static void Vector(Vector3 value)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentException("Expected finite airflow vector.");
    }
}
