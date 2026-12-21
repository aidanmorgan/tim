using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public readonly record struct LocalColliderReference(PackageBodyIndex Body, BodyColliderIndex Collider);

/// <summary>Physical sphere volume is one exact compliant store plus a positive dry core.</summary>
public readonly record struct GasShapeDescriptor(LocalGasStoreId Store, PackageBodyIndex Body,
    BodyColliderIndex Collider, float DryRadius);

/// <summary>An integrity observer (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): it measures each other body's normal impulse on its
/// owner's colliders against <see cref="Threshold"/> (N·s) for approaches faster than <see cref="MinimumApproachSpeed"/> (m/s), both
/// literal or parameter-bound. <see cref="Form"/> names its colliders: the whole <see cref="Body"/>, or the listed
/// <see cref="Colliders"/> of it. A <see cref="Store"/>, when named, is the gas outlet it opens on its first occurrence.
/// <see cref="Repeat"/> says whether it publishes once a Run or for every separate strike.</summary>
public readonly record struct ContactIntegrityDescriptor(LocalIntegrityObservationId Id, PackageBodyIndex Body,
    ContactOwnerForm Form, IReadOnlyList<BodyColliderIndex> Colliders, LocalGasStoreId? Store, MechanicalValue Threshold,
    MechanicalValue MinimumApproachSpeed, IntegrityRepeat Repeat);

/// <summary>Declared ambient forces are distinct from body gravity. Inventory modulation applies only to acceleration.</summary>
public readonly record struct AmbientLoadDescriptor(PackageBodyIndex Body, WorldAccelerationDeclaration Acceleration,
    MassScalar LinearDrag, LocalGasStoreId? InventoryFraction);

public readonly record struct GasStoreDeclaration(GasStoreId Id, GpuBodyId Body, GasMaterial Material,
    GasEnvelopeState Reference, float BoundaryPressure, float GaugePressure, float Conductance)
{
    public GasPreparation Prepared => IsobaricGas.Prepare(Material, Reference, BoundaryPressure, GaugePressure);

    public void Validate()
    {
        if (Id.Value == 0 || Body.Value == 0) throw new ArgumentException("Invalid gas store identity.");
        Reference.Validate(Material);
        IsobaricGas.ValidateEquilibrium(Material, Prepared.State, BoundaryPressure, GaugePressure);
        if (Reference.Phase != GasInventoryPhase.Charged || Prepared.State.Mass != Reference.Mass)
            throw new ArgumentException("Prepared inventory must preserve the positive reference charge.");
        GasMaterial.Nonnegative(BoundaryPressure); GasMaterial.Positive(GaugePressure); GasMaterial.Nonnegative(Conductance);
        if (!float.IsFinite(Prepared.BoundaryWorkOut) || !float.IsFinite(Prepared.ElasticEnergyChange))
            throw new ArgumentException("Nonfinite preparation work.");
    }
}

public readonly record struct GasShapeDeclaration(GasStoreId Store, GpuColliderId Collider, float DryRadius)
{
    public void Validate()
    {
        if (Store.Value == 0 || Collider.Value == 0) throw new ArgumentException("Invalid gas shape binding.");
        PhysicsDeclarationBounds.Range(DryRadius, 1f / 32f, 16f);
    }
}

public readonly record struct InventoryMassDeclaration(GpuBodyId Body, float DryMass)
{
    public void Validate()
    {
        if (Body.Value == 0) throw new ArgumentException("Invalid inventory mass body.");
        PhysicsDeclarationBounds.Range(DryMass, 1f / 1024f, 1024f);
    }
}

public readonly record struct AmbientLoadDeclaration(GpuBodyId Body, Vector3 Acceleration, float LinearDrag,
    GasStoreId? InventoryFraction)
{
    public void Validate()
    {
        if (Body.Value == 0 || InventoryFraction is { Value: 0 } ||
            !float.IsFinite(Acceleration.X) || !float.IsFinite(Acceleration.Y) || !float.IsFinite(Acceleration.Z) ||
            Acceleration.LengthSquared() > 256f)
            throw new ArgumentException("Invalid ambient load binding.");
        GasMaterial.Nonnegative(LinearDrag);
    }
}

/// <summary>A compiled integrity observer: its owner body, its colliders (every owner form resolved to one set, ascending by identity),
/// the gas store it opens when it names one, its resolved thresholds and how often it publishes.</summary>
public readonly record struct ContactIntegrityDeclaration(IntegrityObservationId Id, GpuBodyId Owner,
    ImmutableArray<GpuColliderId> Colliders, GasStoreId? Store, float Threshold, float MinimumApproachSpeed, IntegrityRepeat Repeat)
{
    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || Store is { Value: 0 })
            throw new ArgumentException("Invalid integrity binding.");
        if (!ClosedSet.IsDefined(Repeat)) throw new AdmissionRefusedException(AdmissionRefusal.UndefinedIntegrityRepeat);
        ContactRowColliders.Validate(Colliders);
        GasMaterial.Nonnegative(Threshold); GasMaterial.Nonnegative(MinimumApproachSpeed);
    }
}

/// <summary>An integrity observer's committed state: Broken from its first occurrence, whose physical time
/// (<see cref="Ordinal"/>, <see cref="EventPhase"/>) goals read, and how many occurrences it has published this Run.</summary>
public readonly record struct IntegrityRead(IntegrityObservationId Id, IntegrityPhase Phase, uint Ordinal, float EventPhase,
    uint OccurrenceCount)
{
    public void Validate()
    {
        if (Id.Value == 0 || !ClosedSet.IsDefined(Phase) || !float.IsFinite(EventPhase) || EventPhase < 0 || EventPhase > 1 ||
            EventPhase != 0 || (Phase == IntegrityPhase.Intact ? Ordinal != 0 || OccurrenceCount != 0 : Ordinal == 0 || OccurrenceCount == 0))
            throw new ArgumentException("Invalid integrity observation.");
    }
}
