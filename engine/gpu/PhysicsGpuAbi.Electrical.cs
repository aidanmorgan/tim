using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

public static partial class PhysicsGpuAbi
{
    public const int ElectricalSourceBytes = 80;
    // Source row: identity U64 at 0, owner body slot, declared enable, f32 capacity, maximum power and initial energy, payment kind
    // (D4), then a shaft-paid source's shaft (ENGINE-SUPPLY-SHAFT-SOURCE S1; NoBody and zeros for every other kind): its revolute
    // slot, f32 maximum torque, cut-in speed and efficiency; then the state: f32 remaining energy, enable, f32 debit, f32 remainder,
    // the transaction count, a shaft-paid source's f32 owed brake work (S2) and committed next-tick offer (S3), and zero padding to
    // the end. Grants are per tick (Multi-Domain §1), so the row carries no phase allowance.
    public const int ElectricalSourceOwnerOffset = 8;
    public const int ElectricalSourceDeclaredEnableOffset = 12;
    public const int ElectricalSourceCapacityOffset = 16;
    public const int ElectricalSourceMaximumPowerOffset = 20;
    public const int ElectricalSourceInitialEnergyOffset = 24;
    public const int ElectricalSourcePaymentOffset = 28;
    public const int ElectricalSourceShaftCoordinateOffset = 32;
    public const int ElectricalSourceShaftTorqueOffset = 36;
    public const int ElectricalSourceShaftCutInOffset = 40;
    public const int ElectricalSourceShaftEfficiencyOffset = 44;
    public const int ElectricalSourceDeclarationBytes = 48;
    public const int ElectricalSourceRemainingOffset = 48;
    public const int ElectricalSourceEnableOffset = 52;
    public const int ElectricalSourceDebitOffset = 56;
    public const int ElectricalSourceRemainderOffset = 60;
    public const int ElectricalSourceTransactionsOffset = 64;
    public const int ElectricalSourceShaftOwedOffset = 68;
    public const int ElectricalSourceShaftOfferOffset = 72;
    private const int ElectricalSourceStatePaddingOffset = 76;
    public const int ElectricalBindingBytes = 16;
    // Binding row: source slot, contact-work storage slot, zero padding.
    public const int ElectricalBindingSourceOffset = 0;
    public const int ElectricalBindingStorageOffset = 4;
    private const int ElectricalBindingPaddingOffset = 8;
    public const int StandingDrawBytes = 16;
    // Standing-draw row (D5): source slot and f32 power, fixed at admission; then the state: the f32 work debited from the source for
    // the draw this tick, and zero padding.
    public const int StandingDrawSourceOffset = 0;
    public const int StandingDrawPowerOffset = 4;
    public const int StandingDrawDeclarationBytes = 8;
    public const int StandingDrawDebitOffset = 8;
    private const int StandingDrawPaddingOffset = 12;

    private static void WriteEnergy(Span<byte> bytes, int offset, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(bytes[offset..], value);

    private static void WriteElectricalAdmission(Span<byte> data, IPhysicsSceneDeclaration scene)
    {
        for (var i = 0; i < scene.Electrical.Sources.Length; i++)
        {
            var source = scene.Electrical.Sources[i];
            var record = data.Slice(scene.Layout.GetElectricalSourceOffset(source.Id), ElectricalSourceBytes);
            U64(record, RecordIdentityOffset, source.Id.Value);
            U32(record, ElectricalSourceOwnerOffset, (uint)scene.Layout.GetBodySlot(source.Owner));
            U32(record, ElectricalSourceDeclaredEnableOffset, (uint)source.Enabled);
            U32(record, ElectricalSourcePaymentOffset, (uint)source.Payment);
            WriteEnergy(record, ElectricalSourceCapacityOffset, source.Capacity.Value);
            WriteEnergy(record, ElectricalSourceMaximumPowerOffset, source.MaximumPower.Value);
            WriteEnergy(record, ElectricalSourceInitialEnergyOffset, source.InitialEnergy.Value);
            WriteEnergy(record, ElectricalSourceRemainingOffset, source.InitialEnergy.Value);
            U32(record, ElectricalSourceEnableOffset, (uint)source.Enabled);
            U32(record, ElectricalSourceShaftCoordinateOffset, NoBody);
            if (source.Shaft is { } shaft)
            {
                U32(record, ElectricalSourceShaftCoordinateOffset, checked((uint)scene.Layout.GetRevoluteSlot(shaft.Coordinate.Value)));
                WriteEnergy(record, ElectricalSourceShaftTorqueOffset, shaft.MaximumTorque);
                WriteEnergy(record, ElectricalSourceShaftCutInOffset, shaft.CutInSpeed);
                WriteEnergy(record, ElectricalSourceShaftEfficiencyOffset, shaft.Efficiency);
            }
        }
        for (var i = 0; i < scene.Electrical.Bindings.Length; i++)
        {
            var binding = scene.Electrical.Bindings[i];
            var record = data.Slice(scene.World.ElectricalBindingOffset(i), ElectricalBindingBytes);
            U32(record, ElectricalBindingSourceOffset, (uint)scene.Layout.GetElectricalSourceSlot(binding.Source));
            U32(record, ElectricalBindingStorageOffset, (uint)scene.Layout.GetEnergyStoreSlot(binding.Storage));
        }
        for (var i = 0; i < scene.Electrical.StandingDraws.Length; i++)
        {
            var draw = scene.Electrical.StandingDraws[i];
            var record = data.Slice(scene.World.StandingDrawOffset(i), StandingDrawBytes);
            U32(record, StandingDrawSourceOffset, (uint)scene.Layout.GetElectricalSourceSlot(draw.Source));
            WriteEnergy(record, StandingDrawPowerOffset, draw.Power.Value);
        }
    }

    public static PhysicsElectricalRead ReadElectrical(ReadOnlySpan<byte> data)
    {
        Header(data);
        var layout = Layout(data);
        var count = layout.ElectricalSources;
        var values = new ElectricalSourceRead[count];
        for (var i = 0; i < count; i++)
        {
            var record = data.Slice(layout.ElectricalSourceOffset(i), ElectricalSourceBytes);
            var owner = R32(record, ElectricalSourceOwnerOffset);
            var payment = R32(record, ElectricalSourcePaymentOffset);
            if (owner >= R32(data, HeaderBodyCountOffset) ||
                payment > byte.MaxValue || !ElectricalSourcePayments.TryGet((ElectricalSourcePayment)payment, out _) ||
                !AllZero(record[ElectricalSourceStatePaddingOffset..]) ||
                R32(record, ElectricalSourceDeclaredEnableOffset) > (uint)ElectricalEnable.Enabled ||
                R32(record, ElectricalSourceEnableOffset) > (uint)ElectricalEnable.Enabled)
                throw new ArgumentException("Invalid electrical source record.");
            // The initial charge is checked against the capacity below, so the fraction passed is 0, which every payment kind admits.
            var shaft = ReadSourceShaft(record, layout, (ElectricalSourcePayment)payment);
            ElectricalSourceDeclaration.ValidateSource((ElectricalSourcePayment)payment, new(RF(record, ElectricalSourceCapacityOffset)),
                new(RF(record, ElectricalSourceMaximumPowerOffset)), 0f, (ElectricalEnable)R32(record, ElectricalSourceDeclaredEnableOffset), shaft);
            var initial = RF(record, ElectricalSourceInitialEnergyOffset);
            var balance = new FiniteEnergyBalance(RF(record, ElectricalSourceRemainingOffset),
                RF(record, ElectricalSourceRemainderOffset));
            balance.Validate(initial);
            if (initial > RF(record, ElectricalSourceCapacityOffset))
                throw new ArgumentException("Invalid finite electrical initial charge.");
            values[i] = new(new(R64(record, RecordIdentityOffset)), new(R64(data, layout.BodyOffset((int)owner))),
                new(RF(record, ElectricalSourceRemainingOffset), RF(record, ElectricalSourceRemainderOffset)),
                new(RF(record, ElectricalSourceDebitOffset)), (ElectricalEnable)R32(record, ElectricalSourceEnableOffset),
                R32(record, ElectricalSourceTransactionsOffset), new(RF(record, ElectricalSourceCapacityOffset)),
                (ElectricalSourcePayment)payment)
            {
                ShaftOwed = new(RF(record, ElectricalSourceShaftOwedOffset)), ShaftOffer = new(RF(record, ElectricalSourceShaftOfferOffset)),
            };
        }
        var seen = new bool[layout.EnergyStores];
        for (var i = 0; i < layout.ElectricalBindings; i++)
        {
            var record = data.Slice(layout.ElectricalBindingOffset(i), ElectricalBindingBytes);
            var source = R32(record, ElectricalBindingSourceOffset); var storage = R32(record, ElectricalBindingStorageOffset);
            if (source >= count || storage >= (uint)layout.EnergyStores || seen[(int)storage] ||
                !AllZero(record[ElectricalBindingPaddingOffset..]))
                throw new ArgumentException("Invalid or ambiguous electrical storage route.");
            seen[(int)storage] = true;
        }
        for (var i = 0; i < layout.StandingDraws; i++)
            ValidateStandingDraw(data.Slice(layout.StandingDrawOffset(i), StandingDrawBytes), layout);
        return PhysicsElectricalRead.FromImmutable(System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(values));
    }

    /// <summary>A shaft-paid source row's shaft ratings (S1), its revolute slot checked against the admitted revolutes; null for any
    /// other kind, whose shaft slot must read NoBody with zero ratings. The coordinate's identity is the scene's, so the value carries
    /// none.</summary>
    private static ElectricalShaftPayment? ReadSourceShaft(ReadOnlySpan<byte> record, PhysicsWorldLayout layout, ElectricalSourcePayment payment)
    {
        var slot = R32(record, ElectricalSourceShaftCoordinateOffset);
        var ratings = (RF(record, ElectricalSourceShaftTorqueOffset), RF(record, ElectricalSourceShaftCutInOffset),
            RF(record, ElectricalSourceShaftEfficiencyOffset));
        if (!ElectricalSourcePayments.Of(payment).PaidByShaft)
            return slot == NoBody && ratings == (0f, 0f, 0f) ? null : throw new ArgumentException("Invalid electrical source record.");
        if (slot >= (uint)layout.Revolutes) throw new ArgumentException("Invalid electrical source record.");
        return new(default, ratings.Item1, ratings.Item2, ratings.Item3);
    }

    /// <summary>Every standing draw's committed row (D5), in binding order: its source slot, power and the work debited for it in the
    /// committed tick. A row naming no admitted source, a power outside the finite positive domain, a debit that is negative or not
    /// finite, or nonzero padding is refused.</summary>
    public static StandingDrawRead[] ReadStandingDraws(ReadOnlySpan<byte> data)
    {
        Header(data);
        var layout = Layout(data);
        var draws = new StandingDrawRead[layout.StandingDraws];
        for (var i = 0; i < draws.Length; i++)
        {
            var record = data.Slice(layout.StandingDrawOffset(i), StandingDrawBytes);
            ValidateStandingDraw(record, layout);
            draws[i] = new((int)R32(record, StandingDrawSourceOffset), new(RF(record, StandingDrawPowerOffset)),
                new(RF(record, StandingDrawDebitOffset)));
        }
        return draws;
    }

    /// <summary>One standing draw's record (D5) is admissible: an admitted source slot, a finite positive power, a finite debit of at
    /// least 0 and zero padding. Allocation-free, so every committed read runs it.</summary>
    private static void ValidateStandingDraw(ReadOnlySpan<byte> record, PhysicsWorldLayout layout)
    {
        var source = R32(record, StandingDrawSourceOffset);
        var power = RF(record, StandingDrawPowerOffset); var debit = RF(record, StandingDrawDebitOffset);
        if (source >= (uint)layout.ElectricalSources || !float.IsFinite(power) || power <= 0f || !float.IsFinite(debit) || debit < 0f ||
            !AllZero(record[StandingDrawPaddingOffset..]))
            throw new ArgumentException("Invalid standing draw record.");
    }

    private static void ValidateElectricalCandidate(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> previous)
    {
        var before = ReadElectrical(previous); var after = ReadElectrical(candidate);
        after.ValidateAdvance(before);
        var layout = Layout(previous);
        if (!candidate[layout.ElectricalBindingsOffset..layout.StandingDrawsOffset].SequenceEqual(previous[layout.ElectricalBindingsOffset..layout.StandingDrawsOffset]))
            throw new ArgumentException("Electrical routes changed during a Run.");
        for (var i = 0; i < layout.StandingDraws; i++)
            if (!candidate.Slice(layout.StandingDrawOffset(i), StandingDrawDeclarationBytes)
                    .SequenceEqual(previous.Slice(layout.StandingDrawOffset(i), StandingDrawDeclarationBytes)))
                throw new ArgumentException("Standing draw declaration changed during a Run.");
        var steps = R32(candidate, HeaderSourceOrdinalOffset) - R32(previous, HeaderSourceOrdinalOffset);
        // A source's grants are made once per tick, P × the tick's duration (Multi-Domain §1); its lanes (each drive slot and each
        // airflow source) pay at most once per substep and its storage routes and standing draws are paid once per tick.
        var tickSeconds = steps * RevoluteRows.SubstepSeconds;
        var stores = ReadEnergyStores(candidate);
        var supplied = new bool[stores.Length];
        for (var i = 0; i < after.Count; i++)
        {
            var offset = layout.ElectricalSourceOffset(i);
            if (!candidate.Slice(offset, ElectricalSourceDeclarationBytes).SequenceEqual(previous.Slice(offset, ElectricalSourceDeclarationBytes)))
                throw new ArgumentException("Electrical source declaration changed.");
            if (after[i].Transactions > (ulong)steps * ((uint)layout.AirflowSources + (uint)layout.Prismatics + (uint)layout.Revolutes) +
                (uint)layout.ElectricalBindings + (uint)layout.StandingDraws)
                throw new ArgumentException("Electrical transaction count exceeds admitted consumers.");
            var grant = after[i].Enabled == ElectricalEnable.Enabled
                ? RF(candidate, offset + ElectricalSourceMaximumPowerOffset) * tickSeconds : 0f;
            PhysicsReadValidation.ValidateElectricalBudget(after[i].Debit.Value, after[i].Transactions, before[i].Balance, grant,
                after[i].Payment, before[i].ShaftOffer.Value);
            // A shaft-paid source's next offer is at most its power limit over the tick (S2): the cadence is unchanged across candidates.
            if (after[i].ShaftOffer.Value > RF(candidate, offset + ElectricalSourceMaximumPowerOffset) * tickSeconds)
                throw new ArgumentException("Shaft-paid source offer exceeds its power limit.");
            ValidateElectricalCredits(candidate, layout, stores, supplied, i, after[i]);
        }
        for (var i = 0; i < stores.Length; i++)
            if (!supplied[i] && stores[i].CommitSupplied.Value != 0)
                throw new ArgumentException("Unconnected storage received electrical work.");
    }
    /// <summary>The source's connected credits, each storage route's committed supply, each supply-paid airflow source's committed
    /// work and each standing draw's committed debit on this source, are funded by its debit.</summary>
    private static void ValidateElectricalCredits(ReadOnlySpan<byte> candidate, PhysicsWorldLayout layout,
        EnergyStoreRead[] stores, bool[] supplied, int supply, ElectricalSourceRead source)
    {
        float maximum = 0, sum = 0;
        ulong terms = 0;
        var count = (long)layout.ElectricalBindings + layout.AirflowSources + layout.StandingDraws;
        for (long row = 0; row < count; row++)
            maximum = MathF.Max(maximum, ConnectedCredit(candidate, layout, stores, supplied, supply, row));
        var scale = MathF.Max(source.Debit.Value, maximum);
        for (long row = 0; row < count; row++)
        {
            var value = ConnectedCredit(candidate, layout, stores, supplied, supply, row);
            if (value == 0) continue;
            terms++;
            sum += value / scale;
        }
        PhysicsReadValidation.ValidateConnectedCredits(source.Debit.Value, source.Transactions, maximum, sum, terms);
    }

    private static float ConnectedCredit(ReadOnlySpan<byte> candidate, PhysicsWorldLayout layout,
        EnergyStoreRead[] stores, bool[] supplied, int supply, long row)
    {
        if (row < layout.ElectricalBindings)
        {
            var binding = layout.ElectricalBindingOffset((int)row);
            if (R32(candidate, binding + ElectricalBindingSourceOffset) != supply) return 0;
            var slot = (int)R32(candidate, binding + ElectricalBindingStorageOffset);
            supplied[slot] = true;
            return stores[slot].CommitSupplied.Value;
        }
        if (row >= (long)layout.ElectricalBindings + layout.AirflowSources)
        {
            var draw = layout.StandingDrawOffset((int)(row - layout.ElectricalBindings - layout.AirflowSources));
            return R32(candidate, draw + StandingDrawSourceOffset) == supply ? RF(candidate, draw + StandingDrawDebitOffset) : 0;
        }
        var airflow = layout.AirflowSourceOffset((int)(row - layout.ElectricalBindings));
        return ContinuousWorkInputs.PaysFromSupply((ContinuousWorkInputKind)R32(candidate, airflow + AirflowInputKindOffset)) &&
            R32(candidate, airflow + AirflowElectricalOffset) == supply
            ? RF(candidate, airflow + AirflowCommitWorkOffset) : 0;
    }

}
