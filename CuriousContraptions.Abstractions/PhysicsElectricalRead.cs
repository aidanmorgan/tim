using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

/// <summary>One standing draw's committed row (D5): its source's slot, its power and the work granted to it in the committed tick,
/// which its source paid apart from rounding.</summary>
public readonly record struct StandingDrawRead(int SourceSlot, Watts Power, Joules Debit);

/// <summary>One source's committed state with its declared capacity (J) and payment kind, from which its one empty test is read.</summary>
public readonly record struct ElectricalSourceRead(ElectricalSourceId Id, GpuBodyId Owner, FiniteEnergyBalance Balance,
    Joules Debit, ElectricalEnable Enabled, uint Transactions, Joules Capacity, ElectricalSourcePayment Payment)
{
    public Joules Remaining => new(Balance.Display);

    /// <summary>A shaft-paid source's collected work (S2): what its shaft has paid for and its consumers have not yet drawn, at most its
    /// power limit over one tick, which it offers in the next tick; 0 at admission and for every other payment kind.</summary>
    public Joules ShaftCollected { get; init; }

    /// <summary>Whether the source can pay, by its payment kind's row (<see cref="ElectricalSourcePaymentRoute.Charged"/>): a
    /// store-paid source while its balance is at least its minimum payable work, 2⁻¹⁸ of its capacity (Multi-Domain §1, empty source);
    /// a shaft-paid source while it holds collected work (S3); an unlimited source always. A source that is not charged
    /// closes no route, offers nothing and reads unavailable.</summary>
    public bool Charged => ElectricalSourcePayments.Of(Payment).Charged(Balance, Capacity.Value, ShaftCollected.Value);

    public bool Available => Enabled == ElectricalEnable.Enabled && Charged;

    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || !ClosedSet.IsDefined(Enabled) || !ElectricalSourcePayments.TryGet(Payment, out _))
            throw new ArgumentException("Invalid electrical observation identity.");
        if (!float.IsFinite(Capacity.Value) || Capacity.Value < 0f)
            throw new ArgumentException("Invalid electrical source capacity.");
        Balance.Validate(Capacity.Value);
        Debit.Validate(float.MaxValue);
        ShaftCollected.Validate(float.MaxValue);
        if (!ElectricalSourcePayments.Of(Payment).PaidByShaft && ShaftCollected.Value != 0f)
            throw new ArgumentException("Only a shaft-paid source carries collected work.");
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
                !this[i].Capacity.HasSameBits(other[i].Capacity) || !this[i].ShaftCollected.HasSameBits(other[i].ShaftCollected)) return false;
        return true;
    }
}
