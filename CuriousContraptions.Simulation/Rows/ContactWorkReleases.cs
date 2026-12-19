using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One occurrence L8 marked (<see cref="ContactWorkReleases.Commit"/>): the index of the contact point it reports among the
/// substep's sorted points (its pair's most loaded point), its work's release row (−1 for a release below the TargetSpeed floor,
/// which adds no row), its work's slot in L1's table and its target's body identity.</summary>
internal readonly record struct ContactWorkMark(int Point, int Release, ulong Work, ulong Target);

/// <summary>One latched <c>ContactWork</c> as L1 holds it for a tick (Multi-Domain §1, contact work): its slot in the L1 table (the
/// release row's source handle), its stable record identity (the key its committed occurrences carry), its owner's body slot, its
/// admission speed and <c>TargetSpeed</c> (m/s), its store's payer handle (the store handle; −1 for a store-less work, whose
/// <c>TargetSpeed</c> is 0, so it adds no release row and never reaches a payer) and its <c>Cooldown</c> in event ordinals.</summary>
internal readonly record struct ContactWorkRule(ulong Work, ulong Identity, int Owner, float AdmissionSpeed, float TargetSpeed, int Store,
    uint Cooldown);

/// <summary>L1's <c>ContactWork</c> table as L4 reads it (Multi-Domain §1, contact work; the release-row hook of
/// <see cref="ContactRowAssembly"/>). A release belongs to its owner body and its target body, whichever of their colliders touch. A
/// work releases on a contact point when one of the point's bodies is its owner, static, and the other a dynamic body its target
/// selector admits; when the normal row's approach at substep start is at least its admission speed; when its cooldown since the
/// pair's last committed occurrence has passed, measured in event ordinals (the tick's source ordinal plus the substep plus one); and
/// when the work has not already released on that target this tick. Works are tried in slot order, each call returning the next work
/// that releases on the point; each work releases on a target at most once a tick, on its first such point in the canonical pair order,
/// so two works on one owner release independently. L8 marks a release as an occurrence when
/// any normal row between its two bodies carried impulse (<see cref="Commit"/>); a release none of whose rows carried any starts no
/// cooldown and may release again. A discarded candidate's occurrences are forgotten by the per-tick rebuild: every tick's row
/// prologue clears and reloads the reader (<see cref="Clear"/>, <see cref="Add"/>), adds only the device's committed occurrences
/// (<see cref="Committed"/>) and starts the tick with no release (<see cref="BeginTick"/>).</summary>
internal sealed class ContactWorkReleases : IContactWorkReleases
{
    private readonly List<ContactWorkRule> _rules = [];
    private readonly HashSet<(int Rule, int Body)> _targets = [];
    private readonly Dictionary<(ulong Identity, ulong Target), uint> _committed = [];
    private readonly HashSet<(ulong Work, ulong Target)> _tick = [], _substep = [];
    private readonly List<(SimBody Owner, SimBody Target, ulong Work, ulong Identity)> _pending = [];
    private uint _sourceOrdinal, _ordinal;

    /// <summary>Forgets every work, target and committed occurrence, at each tick's prologue (<c>LoadContactWorks</c>, its only caller),
    /// which then rebuilds the reader from the committed world and interactions.</summary>
    public void Clear()
    {
        _rules.Clear(); _targets.Clear(); _committed.Clear();
        _tick.Clear(); _substep.Clear(); _pending.Clear();
    }

    /// <summary>Adds the next work in slot order with the dynamic body slots its target selector admits.</summary>
    public void Add(ContactWorkRule rule, IEnumerable<int> targets)
    {
        var index = _rules.Count;
        _rules.Add(rule);
        foreach (var body in targets) _targets.Add((index, body));
    }

    /// <summary>Records a committed occurrence of the work with identity <paramref name="identity"/> on target
    /// <paramref name="target"/> (its body identity) at event ordinal <paramref name="eventOrdinal"/>, the start of its cooldown.</summary>
    public void Committed(ulong identity, ulong target, uint eventOrdinal) => _committed[(identity, target)] = eventOrdinal;

    /// <summary>Starts a tick whose source ordinal is <paramref name="sourceOrdinal"/>: no pair has released in it yet.</summary>
    public void BeginTick(uint sourceOrdinal)
    {
        _sourceOrdinal = sourceOrdinal;
        _tick.Clear(); _substep.Clear(); _pending.Clear();
    }

    /// <summary>Starts substep <paramref name="substep"/> of the tick: its event ordinal is the source ordinal plus the substep plus one.</summary>
    public void BeginSubstep(int substep)
    {
        _ordinal = _sourceOrdinal + (uint)substep + 1;
        _substep.Clear(); _pending.Clear();
    }

    public bool TryRelease(ContactPoint point, float approach, out ContactWorkRelease release)
    {
        release = default;
        for (var r = 0; r < _rules.Count; r++)
        {
            var rule = _rules[r];
            SimBody target;
            if (Owns(point.A, rule) && point.B.Motion == RigidMotionKind.Dynamic) target = point.B;
            else if (Owns(point.B, rule) && point.A.Motion == RigidMotionKind.Dynamic) target = point.A;
            else continue;
            if (!_targets.Contains((r, target.BodySlot)) || approach < rule.AdmissionSpeed) continue;
            var identity = (ulong)target.BodyIdHigh << 32 | target.BodyIdLow;
            if (_tick.Contains((rule.Work, identity)) || _substep.Contains((rule.Work, identity))) continue;
            if (_committed.TryGetValue((rule.Identity, identity), out var last) && _ordinal < last + rule.Cooldown) continue;
            _substep.Add((rule.Work, identity));
            _pending.Add((target == point.A ? point.B : point.A, target, rule.Work, identity));
            release = new(rule.Work, rule.Store, rule.TargetSpeed);
            return true;
        }
        return false;
    }

    /// <summary>L8: marks each release of the substep any of whose normal rows between its owner and its target carried impulse as the
    /// tick's occurrence of its pair: <paramref name="points"/> the sorted contact points, <paramref name="normalRows"/> each point's
    /// normal row, <paramref name="releases"/> the substep's release rows and <paramref name="impulses"/> the committed impulses. A
    /// release below the TargetSpeed floor adds no row, yet its admitted bump is still an occurrence (Passive). Appends each occurrence
    /// it marks to <paramref name="marks"/>, reporting the pair's most loaded point (the first in canonical order on a tie) and its
    /// work's release row on that pair, and returns how many it marked.</summary>
    public int Commit(IReadOnlyList<ContactPoint> points, ReadOnlySpan<int> normalRows, IReadOnlyList<ContactReleaseRow> releases,
        ReadOnlySpan<float> impulses, List<ContactWorkMark> marks)
    {
        var marked = 0;
        foreach (var (owner, target, work, identity) in _pending)
        {
            var reported = -1; var load = 0f;
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var joins = (point.A == owner && point.B == target) || (point.A == target && point.B == owner);
                if (!joins || !(impulses[normalRows[i]] > load)) continue;
                reported = i; load = impulses[normalRows[i]];
            }
            if (reported < 0 || !_tick.Add((work, identity))) continue;
            var row = -1;
            foreach (var release in releases)
                if (release.Work == work && ContactRowAssembly.SameBodies(points[release.Point], points[reported])) row = release.Row;
            marks.Add(new(reported, row, work, identity));
            marked++;
        }
        return marked;
    }

    private static bool Owns(SimBody body, ContactWorkRule rule) => body.Motion == RigidMotionKind.Static && body.BodySlot == rule.Owner;
}
