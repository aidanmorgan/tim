using System;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The shaft-paid supply source's law (ENGINE-SUPPLY-SHAFT-SOURCE S2, S3; Multi-Domain §1): collect first, then deliver. The
/// source commits one value, the work E it has collected from its shaft and not yet delivered, 0 ≤ E ≤ P·dt. A tick offers E, what its
/// consumers draw leaves E (<see cref="SourcePayment"/>), and in the same tick one shaft-paid row refills it. E lives in the source's
/// world row, so a discarded candidate rolls it back with the world.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    private float[] _shaftAbsorbed = [], _shaftLaneDraws = [];

    /// <summary>L2S: each shaft-paid source with room in E brakes its shaft this substep with one shaft-paid row, down to its cut-in
    /// speed and by at most the shaft work that fills the room (S4). The room is P·dt − E and what the source's lanes drew in the tick's
    /// previous substep, which they are taken to draw again before this substep's work is collected: without it a steady drive leaves E
    /// one substep's draw short at every tick end, and the source delivers less the shorter the tick. A source with no room emits no
    /// row.</summary>
    private void AddShaftSourceInputs(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        Scratch(ref _shaftAbsorbed, layout.ElectricalSources);
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            if (!SourceRoute(world, offset).PaidByShaft) continue;
            var room = ShaftCapacity(world, offset) - ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset) +
                _shaftLaneDraws[supply];
            _shaftLaneDraws[supply] = 0f;
            if (!(room > 0f)) continue;
            _rowShaftInputs.Add(new(RowSourceTable.ElectricalSources, supply, SourceShaft(world, offset),
                ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftTorqueOffset),
                ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCutInOffset),
                room / ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftEfficiencyOffset)));
        }
    }

    /// <summary>The shaft work supply row <paramref name="r"/> took this substep, J, from the row's own <paramref name="work"/> on the
    /// shaft. A row below its bound holds the shaft at cut-in, and there the solve's rounding leaves impulses of a few f32 steps of the
    /// shaft's speed: work that fails the payable test (<see cref="StorePayable"/>) against ω² ÷ (J·M⁻¹·Jᵀ), twice the shaft's kinetic
    /// energy, is that dust and is not taken, or a coasting shaft would switch its supply on and off. A row at its bound takes all it
    /// was asked to, however heavy the shaft.</summary>
    private float ShaftWorkTaken(int r, float work)
    {
        if (!(work < 0f)) return 0f;
        if (MathF.Abs(_rowPasses.Impulse[r]) >= MathF.Max(_rowTable.Upper[r], -_rowTable.Lower[r])) return -work;
        var speed = work / _rowPasses.Impulse[r];
        var response = 0f;
        for (var e = _rowTable.EntryStart[r]; e < _rowTable.EntryStart[r] + _rowTable.EntryCount[r]; e++)
        {
            var body = _allBodies[(int)_rowTable.EntryBody[e]];
            if (body.Motion != RigidMotionKind.Dynamic) continue;
            response += WorkshopCollisionKernels.InverseInertiaCoupling(body, _rowTable.EntryAngular[e], _rowTable.EntryAngular[e]);
        }
        return StorePayable.Payable(-work, speed * speed / response) ? -work : 0f;
    }

    /// <summary>L8, after the substep's payments: each shaft-paid source collects η times the work its row took from its shaft this
    /// substep, E' = min(P·dt, E + η·a). The row's work a is λ·J·v_after, the measure every drive is charged by, so what a source
    /// collects from a driven shaft is at most η times what the drive paid.</summary>
    private void CollectShaftWork(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            if (!(_shaftAbsorbed[supply] > 0f)) continue;
            var offset = layout.ElectricalSourceOffset(supply);
            var collected = ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset) +
                ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftEfficiencyOffset) * _shaftAbsorbed[supply];
            WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset, MathF.Min(collected, ShaftCapacity(world, offset)));
        }
    }

    /// <summary>The tick's end: a shaft-paid source commits E = 0 when its shaft no longer reaches cut-in, by the test that ends its
    /// brake row (<see cref="CouplingRowAssembly.Reaches"/>), so a stopped shaft supplies nothing even when nothing has drawn what was
    /// collected; and when E fails the payable test against P·dt (Multi-Domain §1, empty source), whatever residue its consumers
    /// left.</summary>
    private void EndShaftTick(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            if (!SourceRoute(world, offset).PaidByShaft) continue;
            var spin = CouplingRowAssembly.Spin(SourceShaft(world, offset), out _);
            if (!CouplingRowAssembly.Reaches(spin, ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCutInOffset)) ||
                !StorePayable.Payable(ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset), ShaftCapacity(world, offset)))
                WriteF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset, 0f);
        }
    }

    /// <summary>The revolute joint the shaft-paid source at <paramref name="offset"/> brakes, by its admitted revolute slot.</summary>
    private SimRevoluteJoint SourceShaft(ReadOnlySpan<byte> world, int offset) =>
        _revoluteJoints[(int)ReadU32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCoordinateOffset)];

    /// <summary>The most a shaft-paid source holds collected: its power limit over one tick, P·dt.</summary>
    private float ShaftCapacity(ReadOnlySpan<byte> world, int offset) =>
        ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceMaximumPowerOffset) * (_rowSubstepsPerTick * WorkshopConstraintSolver.SubstepSeconds);
}
