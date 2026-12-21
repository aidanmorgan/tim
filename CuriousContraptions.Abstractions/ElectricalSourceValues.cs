using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

public readonly record struct ElectricalSourceId(ulong Value);
public readonly record struct Watts(float Value);

/// <summary>How a source pays its lanes (D4): from its own finite store, or without a store.</summary>
public enum ElectricalSourcePayment : byte { Store = 0, Unlimited = 1 }

/// <summary>What one payment kind does, by whether it holds a balance its payments spend. One that holds a balance is charged while
/// that balance passes the store payable test (<see cref="StorePayable.Payable"/>; Multi-Domain §1, empty source), offers
/// min(P × the tick, its balance) and pays each debit up to its balance. One that holds none is always charged, offers P × the tick,
/// pays each debit in full and never reduces its balance; its committed debit records the work it paid.</summary>
public sealed record ElectricalSourcePaymentRoute(bool HoldsBalance)
{
    /// <summary>Whether the source can pay: always for one without a balance, else its balance passes the payable test against
    /// <paramref name="capacity"/>.</summary>
    public bool Charged(FiniteEnergyBalance balance, float capacity) => !HoldsBalance || StorePayable.Payable(balance.Available, capacity);

    /// <summary>The tick budget the source offers its lanes for a tick whose power allowance is <paramref name="allowance"/>
    /// (P × the tick): nothing when it is not charged.</summary>
    public float Offer(FiniteEnergyBalance balance, float capacity, float allowance) =>
        !Charged(balance, capacity) ? 0f : Bound(balance.Available, allowance);

    /// <summary>The most the source can pay in one tick from <paramref name="balance"/> J under its power allowance
    /// <paramref name="allowance"/> (P × the tick): the smaller of the two when it holds a balance, else the allowance alone. The offer
    /// and the committed read's budget check both read it.</summary>
    public float Bound(float balance, float allowance) => HoldsBalance ? MathF.Min(balance, allowance) : allowance;

    /// <summary>The part of <paramref name="work"/> the source pays: at most its balance when it holds one, else all of it.</summary>
    public float Paid(FiniteEnergyBalance balance, float work) => HoldsBalance ? MathF.Min(work, balance.Available) : work;

    /// <summary>What a committed debit of <paramref name="paid"/> J over <paramref name="operations"/> payments takes from the source's
    /// balance: all of it, in as many operations, when it holds one; nothing, in no operation, when it holds none, so its balance stays
    /// exactly as it was.</summary>
    public (float Spent, uint Operations) BalanceDebit(float paid, uint operations) => HoldsBalance ? (paid, operations) : (0f, 0u);
}

/// <summary>The payment table: one row per <see cref="ElectricalSourcePayment"/>, read by the source declaration, the committed source
/// read, the supply graph and the simulation's offers and payments.</summary>
public static class ElectricalSourcePayments
{
    private static readonly FrozenDictionary<ElectricalSourcePayment, ElectricalSourcePaymentRoute> Routes =
        new Dictionary<ElectricalSourcePayment, ElectricalSourcePaymentRoute>
        {
            [ElectricalSourcePayment.Store] = new(HoldsBalance: true),
            [ElectricalSourcePayment.Unlimited] = new(HoldsBalance: false),
        }.ToFrozenDictionary();

    public static bool TryGet(ElectricalSourcePayment payment, out ElectricalSourcePaymentRoute route) =>
        Routes.TryGetValue(payment, out route!);

    /// <summary>The row of a defined <paramref name="payment"/>; an undefined one is refused.</summary>
    public static ElectricalSourcePaymentRoute Of(ElectricalSourcePayment payment) =>
        TryGet(payment, out var route) ? route : throw new ArgumentOutOfRangeException(nameof(payment), payment, "Undefined source payment.");
}

/// <summary>One compiled source, from its owner's declared payment parameters (Story 9A.39; D4). A store-paid source's values lie
/// inside the finite positive f32 domain; an unlimited source declares no capacity and no initial charge.</summary>
public readonly record struct ElectricalSourceDeclaration(ElectricalSourceId Id, GpuBodyId Owner,
    Joules Capacity, Watts MaximumPower, float InitialFraction, ElectricalEnable Enabled, ElectricalSourcePayment Payment)
{
    public Joules InitialEnergy => new(Capacity.Value * InitialFraction);
    public void Validate()
    {
        ValidateSource(Payment, Capacity, MaximumPower, InitialFraction, Enabled);
        if (Id.Value == 0 || Owner.Value == 0)
            throw new ArgumentException("Invalid finite electrical source identity.");
    }

    /// <summary>The source's runtime domain: a defined payment kind, finite positive power and a defined enable state. A source that
    /// holds a balance has an energy store's capacity (<see cref="EnergyStoreDeclaration.ValidateCapacity"/>: a capacity of 0 is
    /// admitted and inert) and an initial fraction in [0, 1]; one that holds none carries neither, so its capacity and initial fraction
    /// are 0.</summary>
    public static void ValidateSource(ElectricalSourcePayment payment, Joules capacity, Watts maximumPower, float initialFraction,
        ElectricalEnable enabled)
    {
        if (!ElectricalSourcePayments.TryGet(payment, out var route) || !float.IsFinite(maximumPower.Value) ||
            maximumPower.Value <= 0f || !ClosedSet.IsDefined(enabled))
            throw new ArgumentException("Invalid electrical source.");
        if (!route.HoldsBalance)
        {
            if (capacity.Value != 0f || initialFraction != 0f)
                throw new ArgumentException("A source without a store carries no store parameters.");
            return;
        }
        EnergyStoreDeclaration.ValidateCapacity(capacity);
        if (!float.IsFinite(initialFraction) || initialFraction is < 0f or > 1f)
            throw new ArgumentException("Invalid electrical source store.");
    }
}

public readonly record struct ElectricalStorageBinding(ElectricalSourceId Source, EnergyStoreId Storage, SupplyNodeId Route);

/// <summary>A standing draw bound to its one potential source (D5): while consumer node <see cref="Route"/> is powered it requests
/// <see cref="Power"/> × the tick from <see cref="Source"/>, debited whole at grant.</summary>
public readonly record struct StandingDrawBinding(ElectricalSourceId Source, SupplyNodeId Route, Watts Power)
{
    /// <summary>A named source and route and a finite positive power.</summary>
    public void Validate()
    {
        if (Source.Value == 0 || Route.Value == 0 || !float.IsFinite(Power.Value) || Power.Value <= 0f)
            throw new ArgumentException("Invalid standing draw.");
    }
}

public enum ElectricalEnable : byte { Disabled = 0, Enabled = 1 }
