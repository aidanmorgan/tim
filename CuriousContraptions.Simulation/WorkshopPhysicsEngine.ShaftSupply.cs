using System;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The shaft-paid supply source's law (ENGINE-SUPPLY-SHAFT-SOURCE S2, S3; Multi-Domain §1): the source holds no balance, pays
/// each debit in full, and its shaft gives up that work over the following substeps through one shaft-paid row. Its owed brake work O
/// and its committed next-tick offer live in its world row, so a discarded candidate rolls both back with the world.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    private float[] _shaftGrantPaid = [], _shaftSubstepPaid = [], _shaftAbsorbed = [], _shaftCarried = [];

    /// <summary>L2T, before the grants: each source's grant-time payments, its substep payments, its shaft's absorbed work and its
    /// carried remainder start the tick at 0.</summary>
    private void BeginShaftTick(int sources)
    {
        Scratch(ref _shaftGrantPaid, sources);
        Scratch(ref _shaftSubstepPaid, sources);
        Scratch(ref _shaftAbsorbed, sources);
        Scratch(ref _shaftCarried, sources);
    }

    /// <summary>A grant-time payment (a storage credit or a standing draw, paid whole at grant) of <paramref name="work"/> by source
    /// <paramref name="slot"/> at <paramref name="offset"/> (<see cref="SourcePayment"/>), recorded so its shaft pays an equal
    /// share of it in each of the tick's substeps (S2). Returns the work paid.</summary>
    private float GrantPayment(Span<byte> world, int offset, int slot, float work)
    {
        var paid = SourcePayment(world, offset, work);
        _shaftGrantPaid[slot] += paid;
        return paid;
    }

    /// <summary>L2S: each shaft-paid source owed brake work O &gt; 0 brakes its shaft this substep with one shaft-paid row of energy O
    /// (S4); a source owed nothing emits no row.</summary>
    private void AddShaftSourceInputs(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            if (!SourceRoute(world, offset).PaidByShaft) continue;
            var owed = ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftOwedOffset);
            if (!(owed > 0f)) continue;
            _rowShaftInputs.Add(new(RowSourceTable.ElectricalSources, supply, SourceShaft(world, offset),
                ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftTorqueOffset), owed));
        }
    }

    /// <summary>L8, after the lanes settle (S2): each shaft-paid source's owed work for the next substep, O' = C + D/η, where C =
    /// max(0, O − a) is what its shaft did not give up of O this substep (a its row's absorbed work) and D is what it paid this
    /// substep: its lanes' debits and an equal share of its grant-time payments. C is kept for the tick-end offer.</summary>
    private void SettleShaftSources(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            if (!SourceRoute(world, offset).PaidByShaft) continue;
            var carried = MathF.Max(0f, ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftOwedOffset) - _shaftAbsorbed[supply]);
            var paid = _shaftGrantPaid[supply] / _rowSubstepsPerTick + _shaftSubstepPaid[supply];
            WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftOwedOffset,
                carried + paid / ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftEfficiencyOffset));
            _shaftCarried[supply] = carried;
        }
        _shaftSubstepPaid.AsSpan().Clear();
        _shaftAbsorbed.AsSpan().Clear();
    }

    /// <summary>The tick's end (S2, S3): each shaft-paid source commits its next tick's offer from its shaft's committed speed |ω|.
    /// At or above its cut-in speed the offer is max(0, min(η·τ_max·|ω|, P)·dt − η·C), C the remainder its shaft did not give up in
    /// the tick's last substep (work it delivered whose brake is still owed reduces what it offers next); below it the offer is 0 and
    /// its owed work is dropped, since a shaft below cut-in supplies nothing.</summary>
    private void CommitShaftOffers(Span<byte> world, PhysicsWorldLayout layout, int steps)
    {
        var seconds = steps * WorkshopConstraintSolver.SubstepSeconds;
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            if (!SourceRoute(world, offset).PaidByShaft) continue;
            var speed = CouplingRowAssembly.ShaftSpeed(SourceShaft(world, offset));
            var offer = 0f;
            if (speed >= ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCutInOffset))
            {
                var efficiency = ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftEfficiencyOffset);
                var power = MathF.Min(efficiency * ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftTorqueOffset) * speed,
                    ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceMaximumPowerOffset));
                offer = MathF.Max(0f, power * seconds - efficiency * _shaftCarried[supply]);
            }
            else WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftOwedOffset, 0f);
            WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftOfferOffset, offer);
        }
    }

    /// <summary>The revolute joint the shaft-paid source at <paramref name="offset"/> brakes, by its admitted revolute slot.</summary>
    private SimRevoluteJoint SourceShaft(ReadOnlySpan<byte> world, int offset) =>
        _revoluteJoints[(int)ReadU32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCoordinateOffset)];
}
