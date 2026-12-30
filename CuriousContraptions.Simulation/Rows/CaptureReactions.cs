using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One branch of a rotary capture as L2S samples it (Multi-Domain §4, one mechanism, Reaction): the rotor and the branch's
/// nozzle body (handles, with their centres of mass), the branch's sample point on the rotor, its source's unit flow axis, its
/// aligned standstill load, its alignment times its force at p = 0 and ω = 0 (N), signed: a branch is driving when this load points
/// toward Ω; and the capture's hinge base (handle) and unit hinge axis, into which the blade impulse's moment about that axis reacts.</summary>
internal readonly record struct CaptureBranch(uint Rotor, Vector3 RotorCentre, uint Nozzle, Vector3 NozzleCentre, Vector3 Sample,
    Vector3 FlowAxis, float StandstillLoad, uint Base, Vector3 HingeAxis);

/// <summary>One impulse L2S applies to a body: its translational part (N·s) and its moment about the body's centre of mass (N·m·s).</summary>
internal readonly record struct BodyImpulse(uint Body, Vector3 Translational, Vector3 Moment);

/// <summary>A driving source's unspent part of a capture row's reserved share (J): what the reaction pair may spend on its payer in the
/// next substep, at most the source's offer to the capture then (<see cref="CaptureReactions.PairBudget"/>). <paramref name="Source"/>
/// is the source's L1 slot.</summary>
internal readonly record struct CaptureShare(int Source, float Unspent);

/// <summary>The rotary capture's reaction (Multi-Domain §4, one mechanism, Reaction). Only the capture row's driving part,
/// max(0, sign(Ω)·λ), is the jet's impulse: L8 records it, over the pitch p the row was emitted at, as the blade impulse
/// max(0, sign(Ω)·λ)/p (N·s) of the capture's driving sources, with each driving source's unspent part of the row's reserved share (the
/// share λ_cap·(|Ω| + ε_v) less the row's positive debit, split over the sources by their parts of E_c, the offers A_c,s·u_s less the
/// pair's work taken from each), and L2S of the next substep applies it along each driving branch's flow axis at its sample on the
/// rotor, shared in proportion to the driving branches' aligned standstill loads, with the paired opposite impulse and its offset moment
/// on that branch's nozzle, so the pair adds no net momentum; the pair's work is capped at those unspent parts, each at most its
/// source's current offer to the capture, and paid from those offers (<see cref="PairBudget"/>, <see cref="PairScale"/>). It is 0 in
/// a Run's first substep. The row's resisting part reacts into the hinge base through the row's own entries, never onto a nozzle. Records are kept per capture
/// declaration (its L1 handle in the airflow L2S step), never per slot. The records a tick's candidate ends with are kept only when the
/// device commits it (<see cref="Keep"/>); a discarded candidate's are rolled back (<see cref="Discard"/>).</summary>
internal sealed class CaptureReactions
{
    private readonly record struct Emitted(float Pitch, float Target, int[] Sources);
    private readonly record struct Record(float Blade, CaptureShare[] Shares);

    private readonly Dictionary<uint, Emitted> _emitted = [];
    private Dictionary<uint, Record> _blade = [], _next = [];
    private readonly Dictionary<uint, Record> _kept = [];
    private readonly Dictionary<int, float> _draws = [];

    /// <summary>L2S: declaration <paramref name="declaration"/> emitted its capture row this substep at pitch <paramref name="pitch"/>
    /// (m/rad) toward Ω = <paramref name="target"/> (rad/s), at or above its cut-in, with its driving sources' L1 slots
    /// <paramref name="sources"/> in the order of the row's consumers.</summary>
    public void Emit(uint declaration, float pitch, float target, ReadOnlySpan<int> sources) =>
        _emitted[declaration] = new(pitch, target, sources.ToArray());

    /// <summary>L8: records each emitted capture row's blade impulse, its driving part over its pitch, from its committed impulse in
    /// <paramref name="impulses"/>, and each driving source's unspent part of the row's reserved share, its debit read from
    /// <paramref name="debits"/>, for the next substep; a capture that emitted no row this substep records none. Each driving source's
    /// part of the rows' positive debits this substep, split by the sources' parts of E_c (their offers less the pair's work taken from
    /// each) as the ledger debits them, is its <see cref="Draw"/>.</summary>
    public void Commit(RowTable table, ReadOnlySpan<float> impulses, ReadOnlySpan<float> debits)
    {
        _next.Clear();
        _draws.Clear();
        foreach (var r in table.Rows)
        {
            if (_emitted.Count == 0) break;
            var key = table.WarmKey[r];
            if (key.Table != RowSourceTable.RowSources || key.Source >> 32 != (ulong)RowSourceStep.Airflow) continue;
            if (!_emitted.TryGetValue((uint)key.Source, out var emitted)) continue;
            var reserved = table.ImpulseCap[r] * (MathF.Abs(table.TargetRelax[r]) + DriveLedger.DriveResidual);
            var unspent = MathF.Max(0f, reserved - MathF.Max(0f, debits[r]));
            var consumers = table.Consumer.AsSpan(table.ConsumerStart[r], table.ConsumerCount[r]);
            if (consumers.Length != emitted.Sources.Length) throw new InvalidOperationException("A capture row names one consumer per driving source.");
            var energy = DriveLedger.Energy(consumers);
            var shares = new CaptureShare[consumers.Length];
            for (var c = 0; c < consumers.Length; c++)
            {
                shares[c] = new(emitted.Sources[c], energy > 0f ? unspent * (consumers[c].Energy / energy) : 0f);
                if (debits[r] > 0f && energy > 0f)
                    _draws[emitted.Sources[c]] = Draw(emitted.Sources[c]) + debits[r] * (consumers[c].Energy / energy);
            }
            _next[(uint)key.Source] = new(DrivingPart(impulses[r], emitted.Target) / emitted.Pitch, shares);
        }
        _emitted.Clear();
        (_blade, _next) = (_next, _blade);
    }

    /// <summary>Source <paramref name="source"/>'s (its L1 slot) draw on its payer through the capture rows this substep (J), its part of
    /// each row's positive debit by its part of E_c (its offer less the pair's work taken from it), as <see cref="Commit"/> recorded
    /// it; 0 when it drove no capture. Each source counts only its own part, so two sources sharing one payer and one capture never
    /// count each other's.</summary>
    public float Draw(int source) => _draws.TryGetValue(source, out var draw) ? draw : 0f;

    /// <summary>The blade impulse (N·s) declaration <paramref name="declaration"/>'s row recorded in the previous substep; 0 when it
    /// recorded none, as in a Run's first substep.</summary>
    public float BladeImpulse(uint declaration) => _blade.TryGetValue(declaration, out var record) ? record.Blade : 0f;

    /// <summary>Each driving source's unspent part of the reserved share declaration <paramref name="declaration"/>'s row recorded in the
    /// previous substep; empty when it recorded none.</summary>
    public ReadOnlySpan<CaptureShare> Shares(uint declaration) => _blade.TryGetValue(declaration, out var record) ? record.Shares : [];

    /// <summary>Keeps the records the committed tick ended with: a later <see cref="Discard"/> returns to them.</summary>
    public void Keep()
    {
        _kept.Clear();
        foreach (var (declaration, record) in _blade) _kept[declaration] = record;
    }

    /// <summary>Rolls the records back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard()
    {
        _emitted.Clear(); _next.Clear(); _blade.Clear(); _draws.Clear();
        foreach (var (declaration, record) in _kept) _blade[declaration] = record;
    }

    /// <summary>A capture row's driving part max(0, sign(Ω)·λ) (N·m·s): the part of its impulse that turns the rotor toward Ω.</summary>
    public static float DrivingPart(float impulse, float target) => MathF.Max(0f, MathF.Sign(target) * impulse);

    /// <summary>The reaction pair's scale (Multi-Domain §4, Reaction): the pair's work at scale s is the kinetic energy its impulses add
    /// at the bodies' velocities when applied, W(s) = K₁s + K₂s² (<paramref name="k1"/> = Σ P·v + L·ω, <paramref name="k2"/> =
    /// ½Σ P·M⁻¹P + L·I⁻¹L over the impulses summed per body), and the scale is the largest s ∈ [0, 1] with W(s) ≤
    /// <paramref name="budget"/>, the sources' <see cref="PairBudget"/>s summed; 1 when the whole pair fits.</summary>
    public static float PairScale(float k1, float k2, float budget) => EnergyCap.Scale(0f, k1, k2, MathF.Max(0f, budget), 0f, 0f);

    /// <summary>A driving source's part of the reaction pair's budget (J): its unspent part of the row's reserved share from the previous
    /// substep, <paramref name="share"/>, at most its offer to the same capture this substep, the energy of its consumer among
    /// <paramref name="offers"/> (<paramref name="sources"/> names each consumer's source slot), since the pair is paid from the
    /// capture's offer before the row; 0 for a source that offers the capture nothing this substep.</summary>
    public static float PairBudget(CaptureShare share, ReadOnlySpan<int> sources, ReadOnlySpan<LedgerConsumer> offers)
    {
        var k = sources.IndexOf(share.Source);
        return k < 0 ? 0f : MathF.Min(share.Unspent, offers[k].Energy);
    }

    /// <summary>L2S: writes into <paramref name="impulses"/> the paired impulses of blade impulse <paramref name="blade"/> (N·s) over
    /// <paramref name="branches"/> toward Ω = <paramref name="target"/>, three per driving branch (its rotor's, its nozzle's, then its
    /// hinge base's), and returns how many it wrote. A branch whose aligned standstill load does not point toward Ω carries none. The
    /// blade impulse's moment about the hinge axis reacts into the hinge base, never into the rotor (coordinator ruling of 11 December
    /// 2026 on an oblique driving branch), so only the capture row turns the rotor whatever the source's orientation; the impulse's
    /// other components act on the rotor as they are.</summary>
    public static int Impulses(float blade, float target, ReadOnlySpan<CaptureBranch> branches, Span<BodyImpulse> impulses)
    {
        var sign = MathF.Sign(target);
        var total = 0f;
        foreach (var branch in branches) total += MathF.Max(0f, sign * branch.StandstillLoad);
        if (!(blade > 0f) || !(total > 0f)) return 0;
        var count = 0;
        foreach (var branch in branches)
        {
            var load = MathF.Max(0f, sign * branch.StandstillLoad);
            if (!(load > 0f)) continue;
            var impulse = branch.FlowAxis * (blade * (load / total));
            var moment = Vector3.Cross(branch.Sample - branch.RotorCentre, impulse);
            var axial = branch.HingeAxis * Vector3.Dot(moment, branch.HingeAxis);
            impulses[count++] = new(branch.Rotor, impulse, moment - axial);
            impulses[count++] = new(branch.Nozzle, -impulse, Vector3.Cross(branch.Sample - branch.NozzleCentre, -impulse));
            impulses[count++] = new(branch.Base, Vector3.Zero, axial);
        }
        return count;
    }
}
