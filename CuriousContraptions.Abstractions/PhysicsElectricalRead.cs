using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

/// <summary>One source's committed state with its declared capacity (J), from which its one empty test is read.</summary>
public readonly record struct ElectricalSourceRead(ElectricalSourceId Id, GpuBodyId Owner, FiniteEnergyBalance Balance,
    Joules Debit, ElectricalEnable Enabled, uint Transactions, Joules Capacity)
{
    public Joules Remaining => new(Balance.Display);

    /// <summary>Whether the source still holds charge: its balance is at least its minimum payable work, 2⁻¹⁸ of its capacity
    /// (Multi-Domain §1, empty source). A source that is not charged closes no route, offers nothing and reads unavailable.</summary>
    public bool Charged => IsCharged(Balance, Capacity.Value);

    public bool Available => Enabled == ElectricalEnable.Enabled && Charged;

    /// <summary>The one empty test of a source (Multi-Domain §1, empty source): the store payable test
    /// (<see cref="StorePayable.Payable"/>) on the balance it can pay, against its declared <paramref name="capacity"/>.</summary>
    public static bool IsCharged(FiniteEnergyBalance balance, float capacity) => StorePayable.Payable(balance.Available, capacity);

    public void Validate()
    {
        if (Id.Value == 0 || Owner.Value == 0 || !Enum.IsDefined(Enabled))
            throw new ArgumentException("Invalid electrical observation identity.");
        if (!float.IsFinite(Capacity.Value) || Capacity.Value < 0f)
            throw new ArgumentException("Invalid electrical source capacity.");
        Balance.Validate(Capacity.Value);
        Debit.Validate(float.MaxValue);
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
            if (this[i].Id != other[i].Id || this[i].Owner != other[i].Owner || this[i].Enabled != other[i].Enabled ||
                this[i].Balance != other[i].Balance || this[i].Transactions != other[i].Transactions || !this[i].Debit.HasSameBits(other[i].Debit) ||
                !this[i].Capacity.HasSameBits(other[i].Capacity)) return false;
        return true;
    }
}
