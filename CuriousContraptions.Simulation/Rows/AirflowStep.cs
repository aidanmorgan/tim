using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One of a rotary capture's branches as its source allocated it (Multi-Domain §4, one mechanism): its source's L1 slot and
/// payer handle, the source's flow speed u_s (m/s), the impulse the source allocated to the branch (N·s) and the branch's aligned
/// standstill load, its alignment times its force at p = 0 and ω = 0 (N), signed.</summary>
internal readonly record struct CaptureBranchAllocation(int Source, int Payer, float FlowSpeed, float Allocation, float StandstillLoad);

/// <summary>The airflow L2S step's laws (Multi-Domain §4, Airflow source and rotary capture, one mechanism), each source in turn: its
/// substep limit from what its payer holds, its branches' allocation by the receiver rule, the reservation of its allocations to
/// receivers other than rotary captures on its payer, and each capture's row-source record. The geometry the step reads (the cone, the
/// line of sight, the branches' requests) is the delivered gather's; the shaft allowance a shaft-paid source's payer holds is
/// <see cref="ShaftAllowances"/>'.</summary>
internal static class AirflowStep
{
    /// <summary>An electrically fed source's consumer handle on the source reservation (Multi-Domain §1, drive request): its request lane
    /// is keyed by it in <see cref="LedgerProvision"/>, beside the drives' joint handles, so the two never coincide.</summary>
    public static ulong Lane(int source) => ((ulong)RowSourceTable.AirflowSources << 32) | (uint)source;

    /// <summary>A source's substep force allowance times the substep, grantedLimit = min(F, P/u, E/(u·Δt))·Δt (N·s): F its force rating
    /// (N), P its power rating (W), u its flow speed (m/s), E (J) what its payer holds for the substep (a store's balance, an electrical
    /// lane's G_sub, or a shaft-paid source's allowance E_shaft) and Δt the substep (s); 0 at u = 0.</summary>
    public static float GrantedLimit(float force, float flowSpeed, float power, float payable, float step) =>
        flowSpeed > 0f ? MathF.Max(0f, MathF.Min(MathF.Min(force * step, power * step / flowSpeed), payable / flowSpeed)) : 0f;

    /// <summary>A source's request on its payer for a substep (J, Multi-Domain §1, drive ledger): the energy its jet carries at its
    /// ratings, u·min(F·Δt, P·Δt/u) = min(F·u, P)·Δt, as an electrical source's lane requests its power rating over the tick; 0 at u = 0.
    /// The sources one store pays split its balance in proportion to their requests.</summary>
    public static float Request(float force, float flowSpeed, float power, float step) =>
        flowSpeed > 0f ? MathF.Max(0f, MathF.Min(force * flowSpeed, power) * step) : 0f;

    /// <summary>The airflow transfer clamps (Multi-Domain §4, Clamps): the velocity change the airflow receiver law gives a body in one
    /// substep stays within 64 m/s² linear and 1024 rad/s² angular acceleration.</summary>
    public const float MaximumAcceleration = 64f, MaximumAngularAcceleration = 1024f;

    /// <summary>A body's transfer scale (Multi-Domain §4, Clamps, proportional scaling): the largest factor in [0, 1] by which the
    /// substep's airflow impulses on it, summed to <paramref name="velocityChange"/> (m/s) and <paramref name="spinChange"/> (rad/s),
    /// keep them within the transfer clamps over a substep of <paramref name="step"/> s; 1 when they fit.</summary>
    public static float TransferScale(Vector3 velocityChange, Vector3 spinChange, float step)
    {
        var scale = 1f;
        var speed = velocityChange.Length();
        if (speed > MaximumAcceleration * step) scale = MaximumAcceleration * step / speed;
        var spin = spinChange.Length();
        if (spin > MaximumAngularAcceleration * step) scale = MathF.Min(scale, MaximumAngularAcceleration * step / spin);
        return scale;
    }

    /// <summary>The receiver rule: a source's branches' requested impulses (N·s), in place, become their allocations within its
    /// <paramref name="limit"/>: each its whole request when the requests fit, otherwise the limit shared in proportion to request.</summary>
    public static void Allocate(Span<float> requests, float limit) =>
        ProportionalAllocation.Grant(requests, MathF.Max(0f, limit), requests);

    /// <summary>Reserves on <paramref name="payer"/> the energy a source's allocations to receivers other than rotary captures carry,
    /// Σ A·u (J), so a capture's excess draws only on what they leave; returns it. <paramref name="capture"/> marks each allocation that
    /// is a capture's branch.</summary>
    public static float ReserveOtherReceivers(LedgerPayers payers, int payer, ReadOnlySpan<float> allocations, ReadOnlySpan<bool> capture,
        float flowSpeed)
    {
        if (capture.Length != allocations.Length) throw new ArgumentException("Each allocation needs its capture mark.");
        var energy = 0f;
        for (var i = 0; i < allocations.Length; i++)
            if (!capture[i]) energy += allocations[i] * flowSpeed;
        payers.Reserved[payer] += energy;
        return energy;
    }

    /// <summary>A capture's consumer set (Multi-Domain §4, Bound and Payment): one consumer per driving source, a source whose branches'
    /// summed aligned standstill load points toward Ω = <paramref name="target"/>, with its payer and the energy its allocation to the
    /// capture carries, A_c,s·u_s (J), A_c,s its branches' allocations summed; appended to <paramref name="column"/> in ascending source
    /// order, with each consumer's source slot appended to <paramref name="sources"/> in the same order. Returns the set's start and
    /// count in the column; below cut-in (Ω = 0) the set is empty.</summary>
    public static (int Start, int Count) CaptureConsumers(ReadOnlySpan<CaptureBranchAllocation> branches, float target,
        List<LedgerConsumer> column, List<int> sources)
    {
        var start = column.Count;
        if (target == 0f) return (start, 0);
        var summed = new SortedDictionary<int, (int Payer, float FlowSpeed, float Allocation, float Load)>();
        foreach (var branch in branches)
        {
            if (summed.TryGetValue(branch.Source, out var sum))
            {
                if (sum.Payer != branch.Payer || sum.FlowSpeed != branch.FlowSpeed)
                    throw new ArgumentException("A source's branches name one payer and one flow speed.");
                summed[branch.Source] = (sum.Payer, sum.FlowSpeed, sum.Allocation + branch.Allocation, sum.Load + branch.StandstillLoad);
            }
            else summed[branch.Source] = (branch.Payer, branch.FlowSpeed, branch.Allocation, branch.StandstillLoad);
        }
        var sign = MathF.Sign(target);
        foreach (var (slot, source) in summed)
        {
            if (!(sign * source.Load > 0f) || !(source.Allocation > 0f)) continue;
            column.Add(new(source.Payer, source.Allocation * source.FlowSpeed));
            sources.Add(slot);
        }
        return (start, column.Count - start);
    }

    /// <summary>A rotary capture's row-source record on its hinge coordinate (+<paramref name="axis"/> on the rotor, −axis on the hinge
    /// base; L4's intake gives a static base no entry), from its response over its branches as allocated: at or above cut-in
    /// (Ω = <see cref="RotaryAirflowResponse.TargetRate"/> ≠ 0) the damper Declared(0, b, Ω), b its resistance, <c>BudgetResolved</c>
    /// one-sided on Ω's side at its standstill impulse b·|Ω|·h, with its consumer set (one consumer per driving source, a start and a
    /// count into the substep's consumer column); below cut-in the passive damper Declared(0, b, 0), <c>Fixed</c> and unbounded, with
    /// no consumer.</summary>
    public static RowSourceRecord CaptureRecord(uint declaration, uint rotor, uint hingeBase, Vector3 axis,
        RotaryAirflowResponse response, float step, int consumerStart, int consumerCount)
    {
        const int entries = 2;
        var target = response.TargetRate;
        if (target == 0f)
            return new(RowSourceStep.Airflow, declaration, 0, entries, rotor, Vector3.Zero, axis, hingeBase, Vector3.Zero, -axis,
                0f, 0f, response.Resistance, 0f, RowBoundKind.Fixed, float.NegativeInfinity, float.PositiveInfinity, 0f, BoxSide.Free);
        return new(RowSourceStep.Airflow, declaration, 0, entries, rotor, Vector3.Zero, axis, hingeBase, Vector3.Zero, -axis,
            0f, 0f, response.Resistance, target, RowBoundKind.BudgetResolved, 0f, 0f,
            response.Resistance * MathF.Abs(target) * step, target > 0f ? BoxSide.Upper : BoxSide.Lower, consumerStart, consumerCount);
    }
}

/// <summary>Each shaft-paid airflow source's allowance (Multi-Domain §4, Airflow source): the jet's work allowance in substep k of a Run
/// is the energy E_shaft its shaft row absorbed in substep k − 1, the negative of that row's L8 charge λ·J·v_after clamped at 0; it
/// carries for exactly that one substep and then expires, and it is 0 in a Run's first substep, so the jet spends only work its shaft
/// has already delivered. Keyed by the source's L1 slot. A tick's candidate keeps its allowances only when the device commits it
/// (<see cref="Keep"/>); a discarded candidate's are rolled back (<see cref="Discard"/>).</summary>
internal sealed class ShaftAllowances
{
    private Dictionary<int, float> _current = [], _next = [];
    private readonly Dictionary<int, float> _kept = [];

    /// <summary>L2S: source <paramref name="source"/>'s E_shaft for this substep (J); 0 when its shaft row absorbed nothing last
    /// substep.</summary>
    public float Allowance(int source) => _current.TryGetValue(source, out var energy) ? energy : 0f;

    /// <summary>L8: source <paramref name="source"/>'s shaft row did <paramref name="work"/> (J, its λ·J·v_after) this substep; what it
    /// absorbed, max(0, −work), is the next substep's allowance.</summary>
    public void Record(int source, float work) => _next[source] = MathF.Max(0f, -work);

    /// <summary>Ends the substep: this substep's records become the next substep's allowances, and every other allowance expires.</summary>
    public void EndSubstep()
    {
        (_current, _next) = (_next, _current);
        _next.Clear();
    }

    /// <summary>Keeps the allowances the committed tick ended with: a later <see cref="Discard"/> returns to them.</summary>
    public void Keep()
    {
        _kept.Clear();
        foreach (var (source, energy) in _current) _kept[source] = energy;
    }

    /// <summary>Rolls the allowances back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard()
    {
        _current.Clear(); _next.Clear();
        foreach (var (source, energy) in _kept) _current[source] = energy;
    }

    /// <summary>Forgets every allowance, kept ones included (a Run's start, Reset).</summary>
    public void Clear()
    {
        _current.Clear(); _next.Clear(); _kept.Clear();
    }
}
