using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One exact row's warm state across substeps (Physics Core §5.5 row laws; L5 writes warm{λ, rowState}): its activity and
/// bound side, its committed impulse λ (which a sleeping island's row commits again each substep, ENGINE-ISLANDS-SLEEP), and the
/// <c>shapeEpoch</c>s its warm key read.</summary>
internal readonly record struct RowWarmState(bool Active, BoxSide Side, float Impulse, uint FirstEpoch, uint SecondEpoch, int Epochs);

/// <summary>Warm states taken out of the store (<see cref="RowWarmStore.Take"/>) until they return to it.</summary>
internal sealed class WarmStates
{
    public readonly List<(RowWarmKey Key, RowWarmState State)> Rows = [];
    public readonly RowWarmStore.Blocks Blocks = new();

    public void Clear() { Rows.Clear(); Blocks.Clear(); }
}

/// <summary>L5's warm state, kept from one substep's commit to the next substep's warm application (Physics Core §5.5 row laws, §5.6
/// item 3). Every row but a <c>Coulomb</c> row is found by its warm key and its colliders' <c>shapeEpoch</c>s, never by its slot. A
/// friction patch's or rolling row's block is found by its collider pair, its family and a previous block of that pair whose patch
/// normal agrees with its own within cos ≥ 0.99 (about 8°), the best-agreeing unclaimed one, each previous block claimed at most once
/// per substep in the order the blocks ask; it keeps each row's accumulated impulse and the committed normal total its Coulomb bound
/// was measured at. A change of clipped feature membership therefore does not break a patch's key. A tick's candidate keeps its warm
/// states only when the device commits it (<see cref="Keep"/>); a discarded candidate's are rolled back to the last kept tick
/// (<see cref="Discard"/>), so a retry starts from the committed world's own warm states.</summary>
internal sealed class RowWarmStore
{
    /// <summary>The friction warm key's normal agreement (Physics Core §5.6 item 3).</summary>
    public const float MatchingNormal = .99f;
    /// <summary>The rows a <c>Coulomb</c> block holds at most: a patch's two tangents and twist, or a rolling block's one or two rows.</summary>
    public const int BlockRows = 3;

    private Dictionary<RowWarmKey, RowWarmState> _rows = [], _nextRows = [];
    private readonly Dictionary<RowWarmKey, RowWarmState> _keptRows = [];
    private Blocks _blocks = new(), _nextBlocks = new();
    private readonly Blocks _keptBlocks = new();
    private int _substep, _keptSubstep;

    /// <summary>The warm state committed for row <paramref name="r"/> last substep, when its warm key and shape epochs match.</summary>
    public bool TryRow(RowTable table, int r, out RowWarmState warm) =>
        _rows.TryGetValue(table.WarmKey[r], out warm) && EpochsMatch(table, r, warm.FirstEpoch, warm.SecondEpoch, warm.Epochs);

    /// <summary>The previous block warm-starting the <c>Coulomb</c> block whose first row is <paramref name="r"/>: of its pair's
    /// previous blocks of its family whose epochs match and whose normal agrees within <see cref="MatchingNormal"/>, the unclaimed one
    /// agreeing best (the earlier on a tie), which this call claims; −1 when none does.</summary>
    public int MatchBlock(RowTable table, int r)
    {
        if (!_blocks.Heads.TryGetValue(BlockKey(table, r), out var entry)) return -1;
        var normal = table.PatchNormal[r];
        var best = -1; var agreement = MatchingNormal;
        for (; entry >= 0; entry = _blocks.Next[entry])
        {
            if (_blocks.Claimed[entry] == _substep) continue;
            if (!EpochsMatch(table, r, _blocks.FirstEpoch[entry], _blocks.SecondEpoch[entry], _blocks.Epochs[entry])) continue;
            var cosine = Vector3.Dot(normal, _blocks.Normal[entry]);
            if (cosine >= agreement && (best < 0 || cosine > agreement)) { best = entry; agreement = cosine; }
        }
        if (best >= 0) _blocks.Claimed[best] = _substep;
        return best;
    }

    /// <summary>The accumulated impulse a matched block held in its row <paramref name="slot"/> (the row's index within its block).</summary>
    public float BlockImpulse(int entry, int slot) => _blocks.Impulse[entry * BlockRows + slot];

    /// <summary>The committed normal total a matched block's Coulomb bound was measured at.</summary>
    public float BlockNormalTotal(int entry) => _blocks.NormalTotal[entry];

    /// <summary>Records row <paramref name="r"/>'s committed state and impulse for the next substep (L8); a discarded row records
    /// nothing.</summary>
    public void CommitRow(RowTable table, int r, bool active, BoxSide side, float impulse)
    {
        var start = table.ShapeEpochStart[r]; var count = table.ShapeEpochCount[r];
        _nextRows[table.WarmKey[r]] = new(active, side, impulse, count > 0 ? table.ShapeEpochs[start] : 0u,
            count > 1 ? table.ShapeEpochs[start + 1] : 0u, count);
    }

    /// <summary>Records the <c>Coulomb</c> block whose first row is <paramref name="r"/>: its rows' committed impulses by slot and the
    /// committed normal total of its normal rows.</summary>
    public void CommitBlock(RowTable table, int r, ReadOnlySpan<float> impulses, float normalTotal)
    {
        var start = table.ShapeEpochStart[r]; var count = table.ShapeEpochCount[r];
        _nextBlocks.Add(BlockKey(table, r), table.PatchNormal[r], impulses, normalTotal, count > 0 ? table.ShapeEpochs[start] : 0u,
            count > 1 ? table.ShapeEpochs[start + 1] : 0u, count);
    }

    /// <summary>Ends the substep: the committed states become the next substep's warm states; uncommitted keys are dropped.</summary>
    public void EndSubstep()
    {
        (_rows, _nextRows) = (_nextRows, _rows);
        _nextRows.Clear();
        (_blocks, _nextBlocks) = (_nextBlocks, _blocks);
        _nextBlocks.Clear();
        _substep++;
    }

    /// <summary>Moves the states row <paramref name="r"/> committed to <paramref name="states"/>: an exact row's own, a <c>Coulomb</c>
    /// row's pair's blocks of its family, whichever of their rows asks first.</summary>
    public void Take(RowTable table, int r, WarmStates states)
    {
        if (table.Bound[r] != RowBoundKind.Coulomb)
        {
            if (_rows.Remove(table.WarmKey[r], out var state)) states.Rows.Add((table.WarmKey[r], state));
            return;
        }
        var key = BlockKey(table, r);
        if (!_blocks.Heads.Remove(key, out var entry)) return;
        for (; entry >= 0; entry = _blocks.Next[entry]) states.Blocks.Add(key, _blocks, entry);
    }

    /// <summary>Adds copies of taken states, for the next warm application.</summary>
    public void Return(WarmStates states)
    {
        foreach (var (key, state) in states.Rows) _rows[key] = state;
        foreach (var (key, head) in states.Blocks.Heads)
            for (var entry = head; entry >= 0; entry = states.Blocks.Next[entry]) _blocks.Add(key, states.Blocks, entry);
    }

    /// <summary>Keeps the warm states the committed tick ended with: a later <see cref="Discard"/> returns to them.</summary>
    public void Keep()
    {
        _keptRows.Clear();
        foreach (var (key, state) in _rows) _keptRows[key] = state;
        _keptBlocks.CopyFrom(_blocks);
        _keptSubstep = _substep;
    }

    /// <summary>Rolls the warm states back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard()
    {
        _rows.Clear();
        foreach (var (key, state) in _keptRows) _rows[key] = state;
        _nextRows.Clear();
        _blocks.CopyFrom(_keptBlocks);
        _nextBlocks.Clear();
        _substep = _keptSubstep;
    }

    private static (ulong Pair, RowFamily Family) BlockKey(RowTable table, int r) => (table.WarmKey[r].Pair, table.Key[r].Family);

    private static bool EpochsMatch(RowTable table, int r, uint first, uint second, int epochs)
    {
        var count = table.ShapeEpochCount[r];
        if (count != epochs) return false;
        var start = table.ShapeEpochStart[r];
        return (count < 1 || table.ShapeEpochs[start] == first) && (count < 2 || table.ShapeEpochs[start + 1] == second);
    }

    /// <summary>One substep's committed <c>Coulomb</c> blocks: flat columns, each pair's blocks of one family chained from a head.</summary>
    internal sealed class Blocks
    {
        public readonly Dictionary<(ulong Pair, RowFamily Family), int> Heads = [];
        public int Count;
        public int[] Next = [], Claimed = [], Epochs = [];
        public Vector3[] Normal = [];
        public float[] NormalTotal = [], Impulse = [];
        public uint[] FirstEpoch = [], SecondEpoch = [];

        public void Clear() { Heads.Clear(); Count = 0; }

        /// <summary>Makes this a copy of <paramref name="other"/>'s blocks.</summary>
        public void CopyFrom(Blocks other)
        {
            Heads.Clear();
            foreach (var (key, head) in other.Heads) Heads[key] = head;
            Count = other.Count;
            Grow(ref Next, Count); Grow(ref Claimed, Count); Grow(ref Epochs, Count); Grow(ref Normal, Count);
            Grow(ref NormalTotal, Count); Grow(ref Impulse, Count * BlockRows); Grow(ref FirstEpoch, Count); Grow(ref SecondEpoch, Count);
            Array.Copy(other.Next, Next, Count); Array.Copy(other.Claimed, Claimed, Count); Array.Copy(other.Epochs, Epochs, Count);
            Array.Copy(other.Normal, Normal, Count); Array.Copy(other.NormalTotal, NormalTotal, Count);
            Array.Copy(other.Impulse, Impulse, Count * BlockRows); Array.Copy(other.FirstEpoch, FirstEpoch, Count);
            Array.Copy(other.SecondEpoch, SecondEpoch, Count);
        }

        /// <summary>Adds a copy of <paramref name="other"/>'s block <paramref name="entry"/> under <paramref name="key"/>.</summary>
        public void Add((ulong Pair, RowFamily Family) key, Blocks other, int entry) =>
            Add(key, other.Normal[entry], other.Impulse.AsSpan(entry * BlockRows, BlockRows), other.NormalTotal[entry],
                other.FirstEpoch[entry], other.SecondEpoch[entry], other.Epochs[entry]);

        public void Add((ulong Pair, RowFamily Family) key, Vector3 normal, ReadOnlySpan<float> impulses, float normalTotal, uint first,
            uint second, int epochs)
        {
            var e = Count++;
            Grow(ref Next, Count); Grow(ref Claimed, Count); Grow(ref Epochs, Count); Grow(ref Normal, Count);
            Grow(ref NormalTotal, Count); Grow(ref Impulse, Count * BlockRows); Grow(ref FirstEpoch, Count); Grow(ref SecondEpoch, Count);
            // A previous block is claimed when its stamp equals the asking substep's; −1 is never one.
            Claimed[e] = -1; Normal[e] = normal; NormalTotal[e] = normalTotal;
            FirstEpoch[e] = first; SecondEpoch[e] = second; Epochs[e] = epochs;
            for (var k = 0; k < BlockRows; k++) Impulse[e * BlockRows + k] = k < impulses.Length ? impulses[k] : 0f;
            // Appended at the chain's end, so a pair's blocks keep their commit order (the canonical order) for ties.
            Next[e] = -1;
            if (!Heads.TryGetValue(key, out var at)) { Heads[key] = e; return; }
            while (Next[at] >= 0) at = Next[at];
            Next[at] = e;
        }

        private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
    }
}
