using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

/// <summary>One standing draw's committed row (D5): its source's slot, its power and the work its source was debited for it in the
/// committed tick.</summary>
public readonly record struct StandingDrawRead(int SourceSlot, Watts Power, Joules Debit);

/// <summary>One source's committed state with its declared capacity (J) and payment kind, from which its one empty test is read.</summary>
public readonly record struct ElectricalSourceRead(ElectricalSourceId Id, GpuBodyId Owner, FiniteEnergyBalance Balance,
    Joules Debit, ElectricalEnable Enabled, uint Transactions, Joules Capacity, ElectricalSourcePayment Payment)
{
    public Joules Remaining => new(Balance.Display);

    /// <summary>A shaft-paid source's committed offer for the next tick (S3): the energy its shaft can give up then, 0 below cut-in
    /// and at admission; 0 for every other payment kind.</summary>
    public Joules ShaftOffer { get; init; }

    /// <summary>A shaft-paid source's owed brake work O (S2): the work it has paid that its shaft has not yet given up, braked in the
    /// next substep; 0 for every other payment kind.</summary>
    public Joules ShaftOwed { get; init; }

    /// <summary>Whether the source can pay, by its payment kind's row (<see cref="ElectricalSourcePaymentRoute.Charged"/>): a
    /// store-paid source while its balance is at least its minimum payable work, 2⁻¹⁸ of its capacity (Multi-Domain §1, empty source);
    /// a shaft-paid source while its committed shaft offer is positive (S3); an unlimited source always. A source that is not charged
    /// closes no route, offers nothing and reads unavailable.</summary>
    public bool Charged => ElectricalSourcePayments.Of(Payment).Charged(Balance, Capacity.Value, ShaftOffer.Value);

    public bool Available => Enabled == ElectricalEnable.Enabled && Charged;

    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || !ClosedSet.IsDefined(Enabled) || !ElectricalSourcePayments.TryGet(Payment, out _))
            throw new ArgumentException("Invalid electrical observation identity.");
        if (!float.IsFinite(Capacity.Value) || Capacity.Value < 0f)
            throw new ArgumentException("Invalid electrical source capacity.");
        Balance.Validate(Capacity.Value);
        Debit.Validate(float.MaxValue);
        ShaftOffer.Validate(float.MaxValue);
        ShaftOwed.Validate(float.MaxValue);
        if (!ElectricalSourcePayments.Of(Payment).PaidByShaft && (ShaftOffer.Value != 0f || ShaftOwed.Value != 0f))
            throw new ArgumentException("Only a shaft-paid source carries shaft state.");
    }
}

public readonly struct PhysicsElectricalRead
{
    // Story 9R.5b: exactly the compiled source population; no fixed source capacity.
    private readonly ImmutableArray<ElectricalSourceRead> _values;
    public int Count => _values.IsDefault ? 0 : _values.Length;
    public ElectricalSourceRead this[int index] => index >= 0 && index < Count ? _values![index] :
        throw new ArgumentOutOfRangeException(nameof(index));
    public PhysicsElectricalRead(ReadOnlySpan<ElectricalSourceRead> values) : this(ImmutableArray.Create(values)) { }

    /// <summary>Retains immutable, identity-ordered values.</summary>
    public static PhysicsElectricalRead FromImmutable(ImmutableArray<ElectricalSourceRead> values) => new(values);

    private PhysicsElectricalRead(ImmutableArray<ElectricalSourceRead> values)
    {
        if (values.IsDefault) values = [];
        for (var i = 0; i < values.Length; i++)
        {
            values[i].Validate();
            if (i > 0 && values[i - 1].Id.Value >= values[i].Id.Value)
                throw new ArgumentException("Electrical observations require ordered unique identities.");
        }
        _values = values;
    }
    public bool HasSameBits(PhysicsElectricalRead other)
    {
        if (Count != other.Count) return false;
        for (var i = 0; i < Count; i++)
            if (this[i].Id != other[i].Id || this[i].Owner != other[i].Owner || this[i].Enabled != other[i].Enabled || this[i].Payment != other[i].Payment ||
                this[i].Balance != other[i].Balance || this[i].Transactions != other[i].Transactions || !this[i].Debit.HasSameBits(other[i].Debit) ||
                !this[i].Capacity.HasSameBits(other[i].Capacity) || !this[i].ShaftOffer.HasSameBits(other[i].ShaftOffer) ||
                !this[i].ShaftOwed.HasSameBits(other[i].ShaftOwed)) return false;
        return true;
    }
}
