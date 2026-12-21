using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public readonly record struct EnergyStoreId(ulong Value);
public readonly record struct LocalEnergyStoreId(uint Value);

/// <summary>Work accepted in one physical commit from an exact finite store.</summary>
public readonly record struct EnergyStoreDebit(EnergyStoreId Store, Joules Work);

/// <summary>A reservoir independent of its charging route and discharge mechanisms. Quantities are joules and watts.</summary>
public readonly record struct EnergyStoreDeclaration(EnergyStoreId Id, GpuBodyId Owner,
    Joules Capacity, Joules InitialEnergy, Watts MaximumChargePower)
{
    public void Validate()
    {
        ValidateCapacity(Capacity);
        ValidateInitialEnergy(InitialEnergy, Capacity);
        if (Id.Value == 0 || Owner.Value == 0 || !float.IsFinite(MaximumChargePower.Value) || MaximumChargePower.Value < 0f)
            throw new ArgumentException("Invalid finite energy store.");
    }

    /// <summary>An energy store's initial energy rule (Multi-Domain §1, conservative settlement): finite, at least 0 and at most the
    /// store's admitted capacity, each refusal typed and none clamped.</summary>
    public static void ValidateInitialEnergy(Joules initial, Joules capacity)
    {
        if (!float.IsFinite(initial.Value)) throw new AdmissionRefusedException(AdmissionRefusal.NonFiniteStoreInitialEnergy);
        if (initial.Value < 0f) throw new AdmissionRefusedException(AdmissionRefusal.NegativeStoreInitialEnergy);
        if (initial.Value > capacity.Value) throw new AdmissionRefusedException(AdmissionRefusal.StoreInitialEnergyAboveCapacity);
    }

    /// <summary>An energy store's capacity rule (Multi-Domain §1, conservative settlement and inert store; every store whose quantity
    /// is joules): finite and at least 0, each refusal typed and none clamped. A capacity of 0, or one whose minimum payable work
    /// rounds to 0, is admitted and inert.</summary>
    public static void ValidateCapacity(Joules capacity)
    {
        if (!float.IsFinite(capacity.Value)) throw new AdmissionRefusedException(AdmissionRefusal.NonFiniteStoreCapacity);
        if (capacity.Value < 0f) throw new AdmissionRefusedException(AdmissionRefusal.NegativeStoreCapacity);
    }
}

/// <summary>Committed balance and cumulative work, independently identified from any actuator or contact: what the store's supplies
/// credited and what its rows were debited, in all and in the last commit.</summary>
public readonly record struct EnergyStoreRead(EnergyStoreId Id, GpuBodyId Owner, FiniteEnergyBalance Balance,
    Joules Supplied, Joules Released, Joules CommitSupplied, Joules CommitReleased, uint Transactions)
{
    public Joules Energy => new(Balance.Display);

    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0) throw new ArgumentException("Invalid energy store identity.");
        Balance.Validate(float.MaxValue);
        CommitSupplied.Validate(float.MaxValue);
        CommitReleased.Validate(float.MaxValue);
        Supplied.Validate(float.MaxValue);
        Released.Validate(float.MaxValue);
    }
}

/// <summary>The energy store's payable and full-charge tests (Multi-Domain §1, contact work and inert store; Physics Core §5.5,
/// finite-work actuator), one rule for the drive ledger, the release admission and the chamber cue; the payable test is also an
/// electrical source's empty test (Multi-Domain §1, empty source).</summary>
public static class StorePayable
{
    /// <summary>A store's minimum payable work as a fraction of its capacity: 2⁻¹⁸, so <c>f32</c> dust never pays.</summary>
    public const float MinimumPayableFraction = 1f / 262144f;

    /// <summary>A store's minimum payable work, 2⁻¹⁸ of its capacity in <c>f32</c>.</summary>
    public static float MinimumPayable(float capacity) => capacity * MinimumPayableFraction;

    /// <summary>An inert store: its minimum payable work rounds to 0 in <c>f32</c> (capacity 0 included), so it pays no kick,
    /// release or drive and never reads charged.</summary>
    public static bool Inert(float capacity) => !(MinimumPayable(capacity) > 0f);

    /// <summary>The payable test on <paramref name="left"/>, the balance the reservations before the payer left: a store that is
    /// not inert holding at least its minimum payable work.</summary>
    public static bool Payable(float left, float capacity) => !Inert(capacity) && left >= MinimumPayable(capacity);

    /// <summary>The full-charge test (a release request's and the chamber cue's): a store that is not inert holding at least its
    /// capacity less its minimum payable work, capacity × (1 − 2⁻¹⁸).</summary>
    public static bool FullyCharged(float left, float capacity) =>
        !Inert(capacity) && left >= capacity - MinimumPayable(capacity);
}

/// <summary>A declared energy expression: either an energy value, or the launch balance of an explicit mass and speed, m·v², the
/// balance one release row capped at balance ÷ (v + ε_v) needs to bring that mass from rest to that speed (the drive ledger's one
/// charge rule, Multi-Domain §1).</summary>
public enum EnergyExpressionKind : byte { Direct, Launch }

public readonly record struct EnergyExpression(EnergyExpressionKind Kind, MechanicalValue Value, MechanicalValue Speed)
{
    public static EnergyExpression Direct(MechanicalValue joules) => new(EnergyExpressionKind.Direct, joules, MechanicalValue.Fixed(0f));
    public static EnergyExpression Launch(MechanicalValue mass, MechanicalValue speed) => new(EnergyExpressionKind.Launch, mass, speed);

    /// <summary>The expression's energy. The value is the declaration's to admit: a store's capacity by
    /// <see cref="EnergyStoreDeclaration.ValidateCapacity"/> (negative or non-finite refused with its typed reason), its initial energy
    /// within that capacity; a launch's speed operand is a magnitude and never negative.</summary>
    public float Evaluate(IReadOnlyDictionary<string, float> parameters)
    {
        if (!ClosedSet.IsDefined(Kind)) throw new ArgumentException("Undefined energy expression.");
        var value = Value.Evaluate(parameters);
        if (Kind == EnergyExpressionKind.Direct)
        {
            if (Speed != MechanicalValue.Fixed(0f)) throw new ArgumentException("Direct energy has no speed operand.");
            return value;
        }
        var speed = Speed.Evaluate(parameters);
        if (speed < 0f) throw new ArgumentException("A launch balance's speed operand is never negative.");
        return value * speed * speed;
    }
}

/// <summary>Package-owned capacity, initial charge and charging demand. The owner is an exact package body.</summary>
public readonly record struct EnergyStoreDescriptor(LocalEnergyStoreId Id, PackageBodyIndex Owner,
    EnergyExpression Capacity, EnergyExpression InitialEnergy, MechanicalValue MaximumChargePower,
    [property: System.Text.Json.Serialization.JsonRequired] ChoicePredicate? Selection = null);
