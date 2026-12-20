namespace CuriousContraptions.Simulation.Rows;

/// <summary>The contact-row kinds the index holds (ENGINE-CONTACT-OBSERVATIONS D1), each with its own row table.</summary>
internal enum ContactRowKind { Trigger, Work, Load, Integrity, Touch }

/// <summary>The one contact-row index (ENGINE-CONTACT-OBSERVATIONS D1): per row kind, collider slot → the rows entered under that
/// collider, as one compressed table per kind. A body-owned row is entered under each of its owner body's colliders, a load row under
/// its supporting colliders and a set-owned row under its set. A contact visits only the rows of its two colliders, so a row on
/// colliders that never touch costs a contact nothing. Rebuilt at each tick's decode, beside the spatial index's body → collider
/// ranges it reads.</summary>
internal sealed class ContactRowIndex
{
    private const int Kinds = (int)ContactRowKind.Touch + 1;
    private readonly List<(ContactRowKind Kind, int Collider, int Row)> _entries = new(32);
    private int[] _start = [], _cursor = [];
    private int[] _rows = [];
    private int _slots;

    /// <summary>Starts a rebuild for a world of <paramref name="colliderSlots"/> collider slots.</summary>
    public void Begin(int colliderSlots)
    {
        _slots = colliderSlots;
        _entries.Clear();
    }

    /// <summary>Enters row <paramref name="row"/> of <paramref name="kind"/> under collider slot <paramref name="collider"/>.</summary>
    public void Add(ContactRowKind kind, int collider, int row)
    {
        if ((uint)collider >= (uint)_slots) throw new ArgumentOutOfRangeException(nameof(collider), collider, "Contact row collider is outside the world.");
        _entries.Add((kind, collider, row));
    }

    /// <summary>Finishes the rebuild: each kind's rows per collider, in the order they were entered.</summary>
    public void Build()
    {
        var size = Kinds * (_slots + 1);
        if (_start.Length < size) { _start = new int[size]; _cursor = new int[size]; }
        Array.Clear(_start, 0, size);
        foreach (var (kind, collider, _) in _entries) _start[At(kind, collider) + 1]++;
        for (var i = 1; i < size; i++) _start[i] += _start[i - 1];
        if (_rows.Length < _entries.Count) _rows = new int[Math.Max(_entries.Count, 2 * _rows.Length)];
        Array.Copy(_start, _cursor, size);
        foreach (var (kind, collider, row) in _entries) _rows[_cursor[At(kind, collider)]++] = row;
    }

    /// <summary>The rows of <paramref name="kind"/> entered under collider slot <paramref name="collider"/>.</summary>
    public ReadOnlySpan<int> Rows(ContactRowKind kind, int collider)
    {
        if ((uint)collider >= (uint)_slots) throw new ArgumentOutOfRangeException(nameof(collider), collider, "Contact collider is outside the indexed world.");
        var at = At(kind, collider);
        return _rows.AsSpan(_start[at], _start[at + 1] - _start[at]);
    }

    private int At(ContactRowKind kind, int collider) => (int)kind * (_slots + 1) + collider;
}
