using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One occurrence L8 marked (<see cref="ContactWorkReleases.Commit"/>): the index of the contact point it reports among the
/// substep's sorted points (its pair's most loaded point), its work's release row (−1 for a release below the TargetSpeed floor,
/// which adds no row), its work's slot in L1's table and its target's body identity.</summary>
internal readonly record struct ContactWorkMark(int Point, int Release, ulong Work, ulong Target);

/// <summary>One latched <c>ContactWork</c> as L1 holds it for a tick (Multi-Domain §1, contact work): its slot in the L1 table (the
/// release row's source handle and its row in the contact-row index's work table), its stable record identity (the key its committed
/// occurrences carry), its owner's body slot, its admission speed and <c>TargetSpeed</c> (m/s), its store's payer handle (the store
/// handle; −1 for a store-less work, whose <c>TargetSpeed</c> is 0, so it adds no release row and never reaches a payer), its
/// <c>Cooldown</c> in event ordinals and its target selector.</summary>
internal readonly record struct ContactWorkRule(ulong Work, ulong Identity, int Owner, float AdmissionSpeed, float TargetSpeed, int Store,
    uint Cooldown, ContactRowTarget Target);

/// <summary>L1's <c>ContactWork</c> table as L4 reads it (Multi-Domain §1, contact work; the release-row hook of
/// <see cref="ContactRowAssembly"/>). A release belongs to its owner body and its target body, whichever of their colliders touch. A
/// point's works are those the contact-row index enters under its two colliders (each work under every collider of its owner, static
/// or dynamic). A work qualifies on the point when the body across from its owner is one its selector admits and the normal row's
/// approach at substep start reaches its admission speed (<see cref="ContactQualification"/>); it then releases when its cooldown
/// since the pair's last committed occurrence has passed, measured in event ordinals (the tick's source ordinal plus the substep plus
/// one), and when the work has not already released on that target this tick. Works are tried in slot order, each call returning the
/// next work that releases on the point; each work releases on a target at most once a tick, on its first such point in the canonical
/// pair order, so two works on one owner release independently. L8 marks a release as an occurrence when any normal row between its
/// two bodies carried impulse (<see cref="Commit"/>); a release none of whose rows carried any starts no cooldown and may release
/// again. A discarded candidate's occurrences are forgotten by the per-tick rebuild: every tick's row prologue clears and reloads the
/// reader (<see cref="Clear"/>, <see cref="Add"/>), adds only the device's committed occurrences (<see cref="Committed"/>) and starts
/// the tick with no release (<see cref="BeginTick"/>).</summary>
internal sealed class ContactWorkReleases : IContactWorkReleases
{
    private readonly List<ContactWorkRule> _rules = [];
    private readonly Dictionary<(ulong Identity, ulong Target), uint> _committed = [];
    private readonly HashSet<(ulong Work, ulong Target)> _tick = [], _substep = [];
    private readonly List<(SimBody Owner, SimBody Target, ulong Work, ulong Identity)> _pending = [];
    private readonly List<(int Rule, bool OwnerIsA)> _qualified = [];
    private readonly Dictionary<(int, int), int> _pendingPairs = [];
    private readonly List<(int Point, float Load)> _reported = [];
    private ContactRowIndex? _index;
    private SolverDiagnostics? _diagnostics;
    private ContactPoint? _point;
    private int _next;
    private uint _sourceOrdinal, _ordinal;

    /// <summary>Forgets every work and committed occurrence, at each tick's prologue (<c>LoadContactWorks</c>, its only caller), which
    /// then rebuilds the reader from the committed world and interactions.</summary>
    public void Clear()
    {
        _rules.Clear(); _committed.Clear();
        _tick.Clear(); _substep.Clear(); _pending.Clear();
    }

    /// <summary>Adds the next work in slot order.</summary>
    public void Add(ContactWorkRule rule) => _rules.Add(rule);

    /// <summary>Records a committed occurrence of the work with identity <paramref name="identity"/> on target
    /// <paramref name="target"/> (its body identity) at event ordinal <paramref name="eventOrdinal"/>, the start of its cooldown.</summary>
    public void Committed(ulong identity, ulong target, uint eventOrdinal) => _committed[(identity, target)] = eventOrdinal;

    /// <summary>Starts a tick whose source ordinal is <paramref name="sourceOrdinal"/>: no pair has released in it yet. A point's works
    /// are read from <paramref name="index"/>, and each point's reads are counted on <paramref name="diagnostics"/>.</summary>
    public void BeginTick(uint sourceOrdinal, ContactRowIndex index, SolverDiagnostics diagnostics)
    {
        _sourceOrdinal = sourceOrdinal;
        (_index, _diagnostics) = (index, diagnostics);
        _tick.Clear(); _substep.Clear(); _pending.Clear();
        _point = null;
    }

    /// <summary>Starts substep <paramref name="substep"/> of the tick: its event ordinal is the source ordinal plus the substep plus one.</summary>
    public void BeginSubstep(int substep)
    {
        _ordinal = _sourceOrdinal + (uint)substep + 1;
        _substep.Clear(); _pending.Clear();
        _point = null;
    }

    public bool TryRelease(ContactPoint point, float approach, out ContactWorkRelease release)
    {
        release = default;
        if (!ReferenceEquals(point, _point)) Qualify(point, approach);
        while (_next < _qualified.Count)
        {
            var (r, ownerIsA) = _qualified[_next++];
            var rule = _rules[r];
            var target = ownerIsA ? point.B : point.A;
            var identity = (ulong)target.BodyIdHigh << 32 | target.BodyIdLow;
            if (_tick.Contains((rule.Work, identity)) || _substep.Contains((rule.Work, identity))) continue;
            if (_committed.TryGetValue((rule.Identity, identity), out var last) && _ordinal < last + rule.Cooldown) continue;
            _substep.Add((rule.Work, identity));
            _pending.Add((ownerIsA ? point.A : point.B, target, rule.Work, identity));
            release = new(rule.Work, rule.Store, rule.TargetSpeed);
            return true;
        }
        return false;
    }

    /// <summary>The works the point qualifies for, in slot order: the index's works under its two colliders, merged, each kept when the
    /// body across from its owner is admitted and the approach reaches its admission speed. Read once per point.</summary>
    private void Qualify(ContactPoint point, float approach)
    {
        if (_index is null || _diagnostics is null) throw new InvalidOperationException("Contact works are read before their tick began.");
        _point = point;
        _next = 0;
        _qualified.Clear();
        var onA = _index.Rows(ContactRowKind.Work, point.ColA.Index);
        var onB = _index.Rows(ContactRowKind.Work, point.ColB.Index);
        for (int a = 0, b = 0; a < onA.Length || b < onB.Length;)
        {
            var ownerIsA = b >= onB.Length || (a < onA.Length && onA[a] <= onB[b]);
            var r = ownerIsA ? onA[a++] : onB[b++];
            var rule = _rules[r];
            if (ContactQualification.Admits(rule.Target, rule.Owner, ownerIsA ? point.B : point.A) &&
                ContactQualification.Reaches(approach, rule.AdmissionSpeed))
                _qualified.Add((r, ownerIsA));
        }
        _diagnostics.RecordRowVisit(ContactRowKind.Work, onA.Length + onB.Length, _qualified.Count);
    }

    /// <summary>L8: marks each release of the substep any of whose normal rows between its owner and its target carried impulse as the
    /// tick's occurrence of its pair: <paramref name="points"/> the sorted contact points, <paramref name="normalRows"/> each point's
    /// normal row, <paramref name="releases"/> the substep's release rows and <paramref name="impulses"/> the committed impulses. A
    /// release below the TargetSpeed floor adds no row, yet its admitted bump is still an occurrence (Passive). The points are read in
    /// one pass for all of the substep's releases, each point joining the release pair of its two bodies. Appends each occurrence it
    /// marks to <paramref name="marks"/>, reporting the pair's most loaded point (the first in canonical order on a tie) and its work's
    /// release row on that pair, and returns how many it marked.</summary>
    public int Commit(IReadOnlyList<ContactPoint> points, ReadOnlySpan<int> normalRows, IReadOnlyList<ContactReleaseRow> releases,
        ReadOnlySpan<float> impulses, List<ContactWorkMark> marks)
    {
        if (_pending.Count == 0) return 0;
        _pendingPairs.Clear(); _reported.Clear();
        foreach (var (owner, target, _, _) in _pending)
            if (_pendingPairs.TryAdd(BodyPair(owner.BodySlot, target.BodySlot), _reported.Count)) _reported.Add((-1, 0f));
        for (var i = 0; i < points.Count; i++)
            if (_pendingPairs.TryGetValue(BodyPair(points[i].A.BodySlot, points[i].B.BodySlot), out var pair) &&
                impulses[normalRows[i]] > _reported[pair].Load)
                _reported[pair] = (i, impulses[normalRows[i]]);
        var marked = 0;
        foreach (var (owner, target, work, identity) in _pending)
        {
            var reported = _reported[_pendingPairs[BodyPair(owner.BodySlot, target.BodySlot)]].Point;
            if (reported < 0 || !_tick.Add((work, identity))) continue;
            var row = -1;
            foreach (var release in releases)
                if (release.Work == work && ContactRowAssembly.SameBodies(points[release.Point], points[reported])) row = release.Row;
            marks.Add(new(reported, row, work, identity));
            marked++;
        }
        return marked;
    }

    private static (int, int) BodyPair(int a, int b) => a < b ? (a, b) : (b, a);
}
