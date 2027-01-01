using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>What a row's slot keeps from one substep's commit to the next substep's warm application (Physics Core §5.5 row laws; L5
/// writes warm{λ, rowState}): whether anything was kept; an exact row's activity and bound side after Relax, those after Push, and its
/// committed impulse λ (X), which a sleeping island's row commits again each substep; and, on the head of a <c>Coulomb</c> block, the
/// block's committed impulse as one vector in space, the sum of its rows' impulses along their directions
/// (<see cref="RowTable.Direction"/>), the committed normal total its bound was measured at, its patch normal and its place in the
/// canonical order.</summary>
internal readonly record struct RowWarm(bool Kept, bool Active, BoxSide Side, Vector3 Impulse, float NormalTotal, Vector3 Normal, int Place)
{
    public bool PushActive { get; init; }
    public BoxSide PushSide { get; init; }
}

/// <summary>A row's warm values and the state a tick keeps. A <c>Coulomb</c> block (a friction patch's or a rolling block's rows) is
/// known by its head, its row of index 0, never by the row that sorts first: a twist row on a driven face acts on fewer bodies and so
/// sorts before it. The heads of one collider pair and family form a ring by slot. A tick's candidate keeps its rows and warm values
/// only when the device commits it (<see cref="Keep"/>); a discarded candidate's are rolled back (<see cref="Discard"/>), so a retry
/// starts from the committed world's own.</summary>
internal sealed partial class RowTable
{
    /// <summary>The friction warm key's normal agreement (Physics Core §5.6 item 3).</summary>
    public const float MatchingNormal = .99f;
    /// <summary>The rows a <c>Coulomb</c> block holds at most: a patch's two tangents and twist, or a rolling block's one or two rows.</summary>
    public const int BlockRows = 3;

    /// <summary>Per slot, the warm values of its row, or of the block it heads.</summary>
    public RowWarm[] Warm = [];
    /// <summary>Per head: the slot of the next head of its pair and family, its own when it is alone (<see cref="NoBlock"/> for a row
    /// that heads none); and the substep in which a block was warmed by it.</summary>
    private int[] _ring = [], _claimed = [];
    private const int NoBlock = -1;
    /// <summary>One head of each ring, asked only when a block joins or leaves.</summary>
    private Dictionary<BlockRingKey, int> _rings = new(new BlockRingKeys());

    // ---- what the last committed tick ended with, and what this tick changed since ----
    private SlotState[] _keptState = [];
    private RowWarm[] _keptWarm = [];
    private int[] _keptEmitted = [];
    private int _keptRowCount, _keptSlotCount;
    private List<int> _insertedInTick = [], _retiredInTick = [];
    private List<(int Row, uint[] Bodies)> _bodiesBefore = [];

    private BlockRingKey RingKey(int r) => new(Key[r].Pair, Key[r].Family);

    private void JoinRing(int r)
    {
        if (_ring[r] == NoBlock) return;
        if (_rings.TryAdd(RingKey(r), r)) { _ring[r] = r; return; }
        var member = _rings[RingKey(r)];
        (_ring[r], _ring[member]) = (_ring[member], r);
    }

    private void LeaveRing(int r)
    {
        if (_ring[r] == NoBlock) return;
        if (_ring[r] == r) { _rings.Remove(RingKey(r)); return; }
        var before = _ring[r];
        while (_ring[before] != r) before = _ring[before];
        _ring[before] = _ring[r];
        _rings[RingKey(r)] = before;
    }

    /// <summary>The head whose kept values warm the block of head <paramref name="r"/>: of the last substep's blocks of its pair and
    /// family whose normal agrees within <see cref="MatchingNormal"/>, the unclaimed one agreeing best (the one that stood earlier in
    /// the canonical order on a tie), which this call claims; −1 when none does.</summary>
    public int MatchBlock(int r)
    {
        var normal = PatchNormal[r];
        var best = -1; var agreement = MatchingNormal;
        var head = r;
        do
        {
            ref readonly var warm = ref Warm[head];
            if (warm.Kept && _claimed[head] != _substep)
            {
                var cosine = Vector3.Dot(normal, warm.Normal);
                if (cosine > agreement || (cosine == agreement && (best < 0 || warm.Place < Warm[best].Place))) { best = head; agreement = cosine; }
            }
            head = _ring[head];
        }
        while (head != r);
        if (best >= 0) _claimed[best] = _substep;
        return best;
    }

    /// <summary>Keeps the rows and warm values the committed tick ended with: a later <see cref="Discard"/> returns to them. Only now
    /// may another row use a slot whose row left during the tick.</summary>
    public void Keep()
    {
        DropRetired();
        foreach (var r in _retiredInTick) { _state[r] = SlotState.Free; _free.Add(r); }
        _retiredInTick.Clear(); _insertedInTick.Clear(); _bodiesBefore.Clear();
        (_keptRowCount, _keptSlotCount) = (RowCount, SlotCount);
        Copy(_state, ref _keptState, SlotCount);
        Copy(Warm, ref _keptWarm, SlotCount);
        Copy(_emitted, ref _keptEmitted, RowCount);
    }

    /// <summary>Returns to the last kept tick: the rows that joined since are gone, those that left have their keys again, and every
    /// slot its state and warm values. The next emission makes the order anew.</summary>
    public void Discard()
    {
        DropRetired();
        foreach (var r in _insertedInTick)
        {
            if (_state[r] != SlotState.Retired) { _slotOf.Remove(Key[r]); LeaveRing(r); }
            _state[r] = SlotState.Free; Warm[r] = default;
            _free.Add(r);
        }
        foreach (var r in _retiredInTick)
        {
            if (r >= _keptSlotCount || _keptState[r] == SlotState.Free) continue;
            _slotOf.Add(Key[r], r);
            JoinRing(r);
        }
        // The first change of a row in the tick, restored last, names the bodies it had at the commit.
        for (var i = _bodiesBefore.Count - 1; i >= 0; i--) SetBodies(_bodiesBefore[i].Row, _bodiesBefore[i].Bodies);
        Copy(_keptState, ref _state, _keptSlotCount);
        Copy(_keptWarm, ref Warm, _keptSlotCount);
        Copy(_keptEmitted, ref _emitted, _keptRowCount);
        RowCount = _keptRowCount;
        for (var i = 0; i < RowCount; i++) _place[_emitted[i]] = i;
        _previousCount = 0; _last = -1;
        _retiredInTick.Clear(); _insertedInTick.Clear(); _bodiesBefore.Clear(); _joined.Clear(); _released.Clear();
        Array.Clear(_placed, 0, SlotCount);
        _ordered = 0; _left = true;
    }

    private static void Copy<T>(T[] from, ref T[] to, int count)
    {
        Grow(ref to, count);
        Array.Copy(from, to, count);
    }
}

/// <summary>The blocks of one collider pair and one family.</summary>
internal readonly record struct BlockRingKey(ulong Pair, RowFamily Family);

/// <summary>Finds a pair's ring; written out for the same reason as <see cref="RowOrderKeys"/>, its hash without the family too.</summary>
internal sealed class BlockRingKeys : IEqualityComparer<BlockRingKey>
{
    public bool Equals(BlockRingKey a, BlockRingKey b) => a.Pair == b.Pair && a.Family == b.Family;

    public int GetHashCode(BlockRingKey key) => (int)((key.Pair * 0x9E3779B97F4A7C15) >> 32);
}
