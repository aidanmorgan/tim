using System.Runtime.InteropServices;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>What a slot of a <see cref="RowTable"/> holds.</summary>
internal enum SlotState : byte
{
    /// <summary>No row; the slot is in the free list.</summary>
    Free,
    /// <summary>A row emitted in this substep, or in the last one until <see cref="RowTable.Sort"/> has run.</summary>
    Live,
    /// <summary>A row that left in this tick. No reader sees it, and its slot waits for the tick's commit before another row may use
    /// it.</summary>
    Retired,
    /// <summary>A contact row of a stored island (<see cref="RestingIslands"/>), set aside with its warm values. No reader sees it until
    /// the island is released.</summary>
    Parked,
}

/// <summary>The slots of the table and the order of its rows. The table lasts for the whole Run: a row keeps its slot, and with it its
/// key and bodies, for as long as every substep emits it. <see cref="Clear"/> begins a substep's emission, <see cref="Add"/> finds the
/// slot of a row that stayed or gives a new row one, and <see cref="Sort"/> takes the rows that were not emitted out of the order and
/// merges the new ones into it. A slot number depends on what came and went before, so nothing reads it as an order: readers walk
/// <see cref="Rows"/> or <see cref="Order"/>.</summary>
internal sealed partial class RowTable
{
    /// <summary>The slots of this substep's rows and of the last one's, as they were emitted.</summary>
    private int[] _emitted = [], _previous = [];
    /// <summary>Per slot: the row's place in its last emission, the substep of that emission, and whether the order holds the row.</summary>
    private int[] _place = [], _stamp = [];
    private bool[] _placed = [];
    private SlotState[] _state = [];
    /// <summary>The next row of the last emission to compare with, the substep's number, and the row opened last (−1 for none).</summary>
    private int _previousCount, _cursor, _substep = 1, _last = -1;
    private Dictionary<RowOrderKey, int> _slotOf = new(new RowOrderKeys());
    private List<int> _free = [], _retired = [], _joined = [];
    /// <summary>The rows of released islands that no emission has had since their release.</summary>
    private List<int> _released = [];
    private bool _left;
    private int _ordered;
    private int[] _orderSpare = [];

    /// <summary>Row slots in the canonical row order, <see cref="RowCount"/> of them after <see cref="Sort"/>.</summary>
    public int[] Order = [];

    /// <summary>The substep's rows.</summary>
    public int RowCount { get; private set; }

    /// <summary>The slots made so far, free ones among them: the length of an array indexed by row slot, never a number of rows.</summary>
    public int SlotCount { get; private set; }

    /// <summary>The slots of the substep's rows, as they were emitted.</summary>
    public ReadOnlySpan<int> Rows => _emitted.AsSpan(0, RowCount);

    /// <summary>How often <see cref="Sort"/> has changed the order. While it stays, the table holds the same rows on the same
    /// bodies.</summary>
    public int Changes { get; private set; }

    /// <summary>The rows that this substep's <see cref="Sort"/> calls put into the order and took out of it. A row that stays but acts on
    /// other bodies counts in both.</summary>
    public int Joined { get; private set; }
    public int Left { get; private set; }

    /// <summary>The rows of the last substep that <see cref="Sort"/> did not find in this one, until the substep ends.</summary>
    public ReadOnlySpan<int> Retired => CollectionsMarshal.AsSpan(_retired);

    /// <summary>Begins a substep's emission.</summary>
    public void Clear()
    {
        RetirePrevious();
        DropRetired();
        (_previous, _emitted) = (_emitted, _previous);
        _previousCount = RowCount;
        RowCount = 0; _cursor = 0; _substep++; _last = -1;
        _joined.Clear();
        Entries = Normals = Consumers = 0;
        Joined = Left = 0;
    }

    /// <summary>The slot for a row of <paramref name="key"/>: its own when the row stayed, else a free one. A row usually follows the
    /// same row as in the last emission, so it is looked for there first.</summary>
    private int SlotFor(in RowOrderKey key, in RowWarmKey warmKey, RowBoundKind bound)
    {
        int r;
        if (_cursor < _previousCount && RowOrderKeys.Same(Key[_previous[_cursor]], key)) r = _previous[_cursor++];
        else if (_slotOf.TryGetValue(key, out r))
        {
            if (_place[r] < _previousCount && _previous[_place[r]] == r) _cursor = _place[r] + 1;
        }
        else r = Insert(key, warmKey, bound);
        if (_stamp[r] == _substep) throw new InvalidOperationException($"Two rows of one substep have the key {key}.");
        if (_state[r] == SlotState.Retired) _retired.Remove(r);
        _state[r] = SlotState.Live;
        if (!_placed[r]) _joined.Add(r);
        _stamp[r] = _substep;
        _place[r] = RowCount;
        _emitted[RowCount++] = r;
        return r;
    }

    private int Insert(in RowOrderKey key, in RowWarmKey warmKey, RowBoundKind bound)
    {
        int r;
        if (_free.Count > 0) { r = _free[^1]; _free.RemoveAt(_free.Count - 1); }
        else
        {
            r = SlotCount++;
            if (SlotCount > Key.Length) EachColumn(new GrowColumns(SlotCount));
        }
        _slotOf.Add(key, r);
        Key[r] = key; WarmKey[r] = warmKey; _coSolveCount[r] = 0;
        _state[r] = SlotState.Live; _placed[r] = false; _stamp[r] = 0; _place[r] = 0; Warm[r] = default;
        _ring[r] = bound == RowBoundKind.Coulomb && key.RowIndex == 0 ? r : NoBlock;
        JoinRing(r);
        _insertedInTick.Add(r);
        return r;
    }

    /// <summary>Ends the row opened last: when its entries act on other bodies than its slot names, they become the row's co-solve key
    /// (sorted) and the row takes a new place in the order.</summary>
    private void CloseRow()
    {
        if (_last < 0) return;
        var r = _last;
        _last = -1;
        var bodies = EntryBody.AsSpan(EntryStart[r], EntryCount[r]);
        if (SameBodies(CoSolveKey(r), bodies)) return;
        if (_coSolveCount[r] > 0) _bodiesBefore.Add((r, CoSolveKey(r).ToArray()));
        SetBodies(r, bodies);
        if (!_placed[r]) return;
        _placed[r] = false; _left = true;
        _joined.Add(r);
    }

    /// <summary>Makes <paramref name="bodies"/>, sorted, the co-solve key of row <paramref name="r"/>.</summary>
    private void SetBodies(int r, ReadOnlySpan<uint> bodies)
    {
        if (bodies.Length > _bodiesPerSlot) WidenBodies(bodies.Length);
        _coSolveCount[r] = bodies.Length;
        var key = _coSolveBodies.AsSpan(r * _bodiesPerSlot, bodies.Length);
        for (var i = 0; i < bodies.Length; i++)
        {
            var at = i;
            for (; at > 0 && key[at - 1] > bodies[i]; at--) key[at] = key[at - 1];
            key[at] = bodies[i];
        }
    }

    /// <summary>Whether two lists without duplicates name the same bodies.</summary>
    private static bool SameBodies(ReadOnlySpan<uint> key, ReadOnlySpan<uint> bodies)
    {
        if (key.Length != bodies.Length) return false;
        foreach (var body in bodies) if (!key.Contains(body)) return false;
        return true;
    }

    /// <summary>Makes room for <paramref name="count"/> bodies in every slot, each slot keeping its own.</summary>
    private void WidenBodies(int count)
    {
        var places = Math.Max(count, 2 * _bodiesPerSlot);
        var wider = new uint[Key.Length * places];
        for (var r = 0; r < SlotCount; r++) CoSolveKey(r).CopyTo(wider.AsSpan(r * places));
        (_coSolveBodies, _bodiesPerSlot) = (wider, places);
    }

    /// <summary>Ends the emission so far and brings <see cref="Order"/> to the canonical row order (Physics Core §8): the rows not emitted
    /// retire, and the new ones, sorted, are merged in one pass. With the rows of the last substep it changes nothing. Rows may be added
    /// after it, and it is then called again.</summary>
    public void Sort()
    {
        CloseRow();
        RetirePrevious();
        RetireReleased();
        if (_joined.Count == 0 && !_left) return;
        Changes++;
        var stayed = 0;
        for (var o = 0; o < _ordered; o++) if (_placed[Order[o]]) Order[stayed++] = Order[o];
        Left += _ordered - stayed;
        Joined += _joined.Count;
        var joined = CollectionsMarshal.AsSpan(_joined);
        Ordering.Sort(joined, ref _orderSpare, new CanonicalOrder(this));
        _ordered = stayed + joined.Length;
        // Merged from the end, so each row that stayed moves once, over the new rows before it.
        for (int old = stayed - 1, add = joined.Length - 1, at = _ordered - 1; add >= 0; at--)
            Order[at] = old >= 0 && CanonicalRowOrder.Compare(this, Order[old], joined[add]) > 0 ? Order[old--] : joined[add--];
        foreach (var r in joined) _placed[r] = true;
        _joined.Clear();
        _left = false;
    }

    /// <summary>Retires the last emission's rows that this one has not.</summary>
    private void RetirePrevious()
    {
        for (var i = 0; i < _previousCount; i++) RetireUnlessEmitted(_previous[i]);
        _previousCount = 0;
    }

    /// <summary>Retires the rows of released islands that this emission has not.</summary>
    private void RetireReleased()
    {
        foreach (var r in _released) RetireUnlessEmitted(r);
        _released.Clear();
    }

    private void RetireUnlessEmitted(int r)
    {
        if (_stamp[r] == _substep || _state[r] != SlotState.Live) return;
        _state[r] = SlotState.Retired;
        _retired.Add(r);
        TakeOutOfOrder(r);
    }

    private void TakeOutOfOrder(int r)
    {
        if (!_placed[r]) return;
        _placed[r] = false; _left = true;
    }

    /// <summary>The substep's end, once its warm values are kept: a row that retired in it leaves its key and its block's ring, and its
    /// values go, so the same row returns cold.</summary>
    public void EndSubstep()
    {
        RetireReleased();
        DropRetired();
    }

    private void DropRetired()
    {
        foreach (var r in _retired)
        {
            _slotOf.Remove(Key[r]);
            LeaveRing(r);
            Warm[r] = default;
            _retiredInTick.Add(r);
        }
        _retired.Clear();
    }

    /// <summary>Sets row <paramref name="r"/> aside in its slot until <see cref="Release"/>.</summary>
    public void Park(int r)
    {
        _state[r] = SlotState.Parked;
        TakeOutOfOrder(r);
    }

    /// <summary>Lets the next emission find row <paramref name="r"/> again; if it does not, the row retires.</summary>
    public void Release(int r)
    {
        if (_state[r] != SlotState.Parked) return;
        _state[r] = SlotState.Live;
        _released.Add(r);
    }

    private readonly struct CanonicalOrder(RowTable table) : IComparer<int>
    {
        public int Compare(int x, int y) => CanonicalRowOrder.Compare(table, x, y);
    }
}

/// <summary>Finds rows by their order key. The hash leaves the family out, which seldom tells two keys apart alone; the library's own
/// comparer would reach the key's enums through interface calls that the compiled worker interprets.</summary>
internal sealed class RowOrderKeys : IEqualityComparer<RowOrderKey>
{
    public static bool Same(in RowOrderKey a, in RowOrderKey b) => a.Pair == b.Pair && a.Source == b.Source && a.RowIndex == b.RowIndex &&
        a.Feature == b.Feature && a.Family == b.Family && a.Table == b.Table;

    public bool Equals(RowOrderKey a, RowOrderKey b) => Same(a, b);

    public int GetHashCode(RowOrderKey key)
    {
        const ulong mix = 0x9E3779B97F4A7C15;
        var hash = (key.Pair * mix) ^ key.Source;
        hash = (hash * mix) ^ ((ulong)(uint)key.RowIndex << 32 | key.Feature);
        hash = (hash * mix) ^ (ulong)key.Table;
        return (int)((hash * mix) >> 32);
    }
}
