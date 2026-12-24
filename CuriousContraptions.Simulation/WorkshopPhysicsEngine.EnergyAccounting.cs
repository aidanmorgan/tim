using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private static FiniteEnergyBalance StoreBalance(ReadOnlySpan<byte> world, int offset) =>
        new(ReadF32(world, offset + PhysicsGpuAbi.EnergyStoreBalanceOffset),
            ReadF32(world, offset + PhysicsGpuAbi.EnergyStoreRemainderOffset));

    private static FiniteEnergyBalance SourceBalance(ReadOnlySpan<byte> world, int offset) =>
        new(ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceRemainingOffset),
            ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceRemainderOffset));

    private static void WriteBalance(Span<byte> world, int bulk, int remainder, FiniteEnergyBalance value)
    {
        WriteF32(world, bulk, value.Bulk);
        WriteF32(world, remainder, value.Remainder);
    }

    /// <summary>L8's store debit (Multi-Domain §1, drive ledger): the work the store's rows were charged this substep, clamped at its
    /// balance, released from the store; the part of the balance the debit does not take stays in the store.</summary>
    private static void StorePayment(Span<byte> world, int offset, float work)
    {
        if (!float.IsFinite(work) || work < 0) throw new ArgumentException("A store debit is a finite nonnegative work.");
        var balance = StoreBalance(world, offset);
        work = MathF.Min(work, balance.Available);
        if (work == 0) return;
        WriteBalance(world, offset + PhysicsGpuAbi.EnergyStoreBalanceOffset,
            offset + PhysicsGpuAbi.EnergyStoreRemainderOffset, balance.Debit(work));
        AddEnergy(world, offset + PhysicsGpuAbi.EnergyStoreReleasedOffset, work);
        AddEnergy(world, offset + PhysicsGpuAbi.EnergyStoreCommitReleasedOffset, work);
        AddTransaction(world, offset + PhysicsGpuAbi.EnergyStoreTransactionsOffset);
    }

    private static void StoreCredit(Span<byte> world, int offset, float work)
    {
        if (work == 0) return;
        var balance = StoreBalance(world, offset);
        var capacity = ReadF32(world, offset + PhysicsGpuAbi.EnergyStoreCapacityOffset);
        WriteBalance(world, offset + PhysicsGpuAbi.EnergyStoreBalanceOffset,
            offset + PhysicsGpuAbi.EnergyStoreRemainderOffset, balance.Credit(work, capacity));
        AddEnergy(world, offset + PhysicsGpuAbi.EnergyStoreSuppliedOffset, work);
        AddEnergy(world, offset + PhysicsGpuAbi.EnergyStoreCommitSuppliedOffset, work);
        AddTransaction(world, offset + PhysicsGpuAbi.EnergyStoreTransactionsOffset);
    }

    /// <summary>The admitted payment row of the source at <paramref name="offset"/> (D4).</summary>
    private static ElectricalSourcePaymentRoute SourceRoute(ReadOnlySpan<byte> world, int offset) =>
        ElectricalSourcePayments.Of((ElectricalSourcePayment)ReadU32(world, offset + PhysicsGpuAbi.ElectricalSourcePaymentOffset));

    /// <summary>A debit of <paramref name="work"/> on the source at <paramref name="offset"/>, by its payment row
    /// (<see cref="ElectricalSourcePaymentRoute.Paid"/>): a store-paid source pays up to its balance and its balance falls by what it
    /// paid; a shaft-paid source pays up to its collected work, which falls by what it paid; an unlimited source pays all of it and
    /// keeps its balance. Each records what it paid as its debit. Returns the work paid.</summary>
    private static float SourcePayment(Span<byte> world, int offset, float work)
    {
        var route = SourceRoute(world, offset);
        var balance = SourceBalance(world, offset);
        var collected = ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset);
        var paid = route.Paid(balance, work, collected);
        if (paid == 0) return 0f;
        if (route.PaidByShaft) WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset, collected - paid);
        if (route.HoldsBalance)
            WriteBalance(world, offset + PhysicsGpuAbi.ElectricalSourceRemainingOffset,
                offset + PhysicsGpuAbi.ElectricalSourceRemainderOffset, balance.Debit(paid));
        AddEnergy(world, offset + PhysicsGpuAbi.ElectricalSourceDebitOffset, paid);
        AddTransaction(world, offset + PhysicsGpuAbi.ElectricalSourceTransactionsOffset);
        return paid;
    }

    private static void AddEnergy(Span<byte> world, int offset, float work) =>
        WriteF32(world, offset, ReadF32(world, offset) + work);

    private static void AddTransaction(Span<byte> world, int offset) =>
        WriteU32(world, offset, checked(ReadU32(world, offset) + 1));

    private static void PrepareStoreCommit(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var i = 0; i < layout.EnergyStores; i++)
        {
            var offset = layout.EnergyStoreOffset(i);
            WriteF32(world, offset + PhysicsGpuAbi.EnergyStoreCommitSuppliedOffset, 0);
            WriteF32(world, offset + PhysicsGpuAbi.EnergyStoreCommitReleasedOffset, 0);
            WriteU32(world, offset + PhysicsGpuAbi.EnergyStoreTransactionsOffset, 0);
        }
    }

    private static void PrepareEnergyCommit(Span<byte> world, PhysicsWorldLayout layout)
    {
        PrepareStoreCommit(world, layout);
        for (var i = 0; i < layout.ElectricalSources; i++)
        {
            var offset = layout.ElectricalSourceOffset(i);
            WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceDebitOffset, 0);
            WriteU32(world, offset + PhysicsGpuAbi.ElectricalSourceTransactionsOffset, 0);
        }
        for (var i = 0; i < layout.AirflowSources; i++)
        {
            var offset = layout.AirflowSourceOffset(i);
            WriteF32(world, offset + PhysicsGpuAbi.AirflowCommitWorkOffset, 0);
            WriteF32(world, offset + PhysicsGpuAbi.AirflowCommitLossOffset, 0);
        }
    }
}
