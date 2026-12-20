using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>Which colliders of its owner body a contact row observes (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): every collider of the
/// body, or a declared non-empty set of them. A single collider is a set of one. Compilation resolves either form to one collider
/// set, so the runtime has one form.</summary>
public enum ContactOwnerForm : byte { Body = 1, Colliders = 2 }

/// <summary>How often an integrity observer publishes in one Run (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): <see cref="Once"/>, only
/// its first occurrence (a part that bursts or breaks stays broken, so later strikes on its remains publish nothing); or
/// <see cref="EveryStrike"/>, an occurrence for each separate strike above its threshold, a pair re-arming when its touch ends (a
/// repeating hit). 0 is undefined and refused.</summary>
public enum IntegrityRepeat : byte { Once = 1, EveryStrike = 2 }

/// <summary>The compiled collider set of a contact row: non-empty, ascending by identity, without repeats.</summary>
public static class ContactRowColliders
{
    public static void Validate(ImmutableArray<GpuColliderId> colliders)
    {
        if (colliders.IsDefaultOrEmpty) throw new AdmissionRefusedException(AdmissionRefusal.EmptyContactColliderSet);
        for (var i = 0; i < colliders.Length; i++)
            if (colliders[i].Value == 0 || (i > 0 && colliders[i].Value <= colliders[i - 1].Value))
                throw new ArgumentException("A contact row's colliders must be distinct and ascending.");
    }

    /// <summary>Every collider of the set belongs to the row's owner body.</summary>
    public static void ValidateOwner(GpuBodyId owner, ImmutableArray<GpuColliderId> colliders,
        IReadOnlyDictionary<GpuColliderId, ColliderDeclaration> declared)
    {
        foreach (var collider in colliders)
            if (!declared.TryGetValue(collider, out var value) || value.Body != owner)
                throw new AdmissionRefusedException(AdmissionRefusal.ContactColliderOutsideOwner);
    }
}

public readonly record struct LocalContactTouchId(uint Value);
public readonly record struct ContactTouchId(ulong Value);

/// <summary>A touch row (Sensors §3): it publishes <c>TouchBegan</c> when a body its <see cref="Target"/> admits starts touching its
/// owner's colliders and <c>TouchEnded</c> when that touch ends. A pair touches in a substep when one of its contact points has a gap
/// of at most <see cref="Tolerance"/> (m, 0 to 1/256) or carried normal impulse; a touch ends at the first tick boundary 0.1 s after
/// its last touching substep, so a solver hop never ends one.</summary>
public readonly record struct ContactTouchDescriptor(LocalContactTouchId Id, PackageBodyIndex Body, ContactOwnerForm Form,
    IReadOnlyList<BodyColliderIndex> Colliders, TargetSelector Target, float Tolerance);

/// <summary>A compiled touch row: its owner body, its resolved colliders, the bodies it admits and its gap tolerance (m).</summary>
public readonly record struct ContactTouchDeclaration(ContactTouchId Id, GpuBodyId Owner, ImmutableArray<GpuColliderId> Colliders,
    BodyTargetSet Targets, float Tolerance)
{
    /// <summary>The largest admitted gap tolerance (m): a sixteenth of the 1/16 m position cell and equal to the thinnest admitted
    /// wall, so a body near but clear of the owner never reads as touching it.</summary>
    public const float MaximumTolerance = 1f / 256;

    public void Validate()
    {
        Targets.Validate();
        if (Id.Value == 0 || Owner.Value == 0 || Targets.Body == Owner) throw new ArgumentException("Invalid touch row identity.");
        ContactRowColliders.Validate(Colliders);
        ValidateTolerance(Tolerance);
    }

    public static void ValidateTolerance(float tolerance)
    {
        if (!float.IsFinite(tolerance) || tolerance < 0f || tolerance > MaximumTolerance)
            throw new AdmissionRefusedException(AdmissionRefusal.TouchToleranceOutsideRange);
    }
}

/// <summary>A touch row's committed counts this Run: touches begun and touches ended. Both only rise, and the touches still open
/// are their difference.</summary>
public readonly record struct ContactTouchRead(ContactTouchId Id, uint BeginCount, uint EndCount)
{
    public void Validate()
    {
        if (Id.Value == 0 || EndCount > BeginCount) throw new ArgumentException("Invalid touch row read.");
    }
}

/// <summary>One committed integrity occurrence as the tick stage reads it in the next tick (Sensors §3, D4): its observer, the
/// other body, the observer's occurrence number and the occurrence's substep.</summary>
public readonly record struct IntegrityOccurrenceRead(IntegrityObservationId Observer, GpuBodyId Other, uint Number, uint Ordinal);
