using System.Numerics;
using System.Runtime.InteropServices;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A body of a stored island as it was when it was set aside.</summary>
internal readonly record struct RestingBody(SimBody Body, ulong Id, Vector3 Position, Quaternion Rotation, float Mass)
{
    public static RestingBody Of(SimBody body) => new(body, body.Id, body.Position, body.Rotation, body.Mass);

    /// <summary>Whether the body still sleeps where it was set aside, among this tick's <paramref name="dynamicBodies"/>.</summary>
    public bool Rests(IReadOnlyList<SimBody> dynamicBodies) =>
        Body.DynamicIndex < dynamicBodies.Count && dynamicBodies[Body.DynamicIndex] == Body && Body.Asleep && Of(Body) == this;
}

/// <summary>One sleeping component set aside whole (Physics Core §5.3, life of an island): its bodies, its contact points in the
/// canonical pair order as last committed, those of them an observer reads, and the slots of its contact rows. It is never altered while it
/// is stored.</summary>
internal sealed class RestingIsland
{
    public readonly List<RestingBody> Bodies = [];
    public readonly List<ContactPoint> Points = [], Observed = [];
    /// <summary>The slots of its contact rows, set aside in the table (<see cref="RowTable.Park"/>).</summary>
    public readonly List<int> Rows = [];
    /// <summary>Whether the last committed tick ended with this island stored, so a discarded tick puts it back.</summary>
    public bool Committed;

    /// <summary>Whether a stored contact point lies on <paramref name="collider"/>.</summary>
    public bool Touches(SimCollider collider)
    {
        foreach (var point in Points) if (point.ColA == collider || point.ColB == collider) return true;
        return false;
    }

    public void Clear()
    {
        Bodies.Clear(); Points.Clear(); Observed.Clear(); Rows.Clear();
        Committed = false;
    }
}

/// <summary>The islands at rest (Physics Core §5.3, life of an island). A component whose every body has slept one whole substep is set
/// aside (<see cref="Add"/>): its contact rows are set aside in their slots of <paramref name="table"/>, and its colliders, contacts and
/// contact rows are worked by no layer. The partition joins its bodies and the sleep rule decides on them as on any others; an island that is then awake returns
/// (<see cref="ReturnWoken"/>). The list is carried state: a tick's candidate keeps it only when the device commits the candidate
/// (<see cref="Keep"/>), and a discarded candidate's is put back (<see cref="Discard"/>).</summary>
internal sealed class RestingIslands(RowTable table, RowAssembler assembler)
{
    private readonly List<RestingIsland> _stored = [], _committed = [], _left = [], _free = [];
    private readonly List<ContactPoint> _returned = [];

    public ReadOnlySpan<RestingIsland> Stored => CollectionsMarshal.AsSpan(_stored);

    /// <summary>How often the list of stored islands has changed.</summary>
    public int Changes { get; private set; }

    /// <summary>The points of the islands the last <see cref="ReturnWoken"/> returned: copies made at the wake, as the contact search makes
    /// the points it finds, now the table's. The stored ones stay as they are for a tick that is discarded.</summary>
    public IReadOnlyList<ContactPoint> Returned => _returned;

    /// <summary>An empty island to fill and then <see cref="Add"/>.</summary>
    public RestingIsland Take()
    {
        if (_free.Count == 0) return new();
        var island = _free[^1];
        _free.RemoveAt(_free.Count - 1);
        return island;
    }

    public void Add(RestingIsland island)
    {
        foreach (var resting in island.Bodies) resting.Body.Resting = island;
        _stored.Add(island);
        Changes++;
    }

    /// <summary>A tick's start, once its bodies are read: every stored island whose bodies the world no longer holds asleep at the stored
    /// pose and mass is released.</summary>
    public void BeginTick(IReadOnlyList<SimBody> dynamicBodies)
    {
        for (var i = _stored.Count - 1; i >= 0; i--)
        {
            var island = _stored[i];
            var rests = true;
            foreach (var resting in island.Bodies) rests &= resting.Rests(dynamicBodies);
            if (rests) foreach (var resting in island.Bodies) resting.Body.Resting = island;
            else Release(island);
        }
    }

    /// <summary>Releases an island whose contacts must be found again: the next emission finds its rows with their warm values, its points
    /// do not return.</summary>
    public void Release(RestingIsland island)
    {
        foreach (var row in island.Rows) table.Release(row);
        foreach (var resting in island.Bodies) resting.Body.Resting = null;
        _stored.Remove(island);
        _left.Add(island);
        Changes++;
    }

    public void ReleaseAll()
    {
        while (_stored.Count > 0) Release(_stored[^1]);
    }

    /// <summary>After the sleep rule: every stored island that is now awake returns to the working tables: copies of its points,
    /// whose rows are emitted again in their slots. True when rows were added, so the table needs its order again.</summary>
    public bool ReturnWoken(RowBodyTable bodies)
    {
        _returned.Clear();
        var rows = table.RowCount;
        for (var i = _stored.Count - 1; i >= 0; i--)
        {
            var island = _stored[i];
            if (bodies.Asleep[island.Bodies[0].Body.DynamicIndex]) continue;
            Release(island);
            var first = _returned.Count;
            foreach (var point in island.Points) _returned.Add(point.Copy());
            assembler.Append(table, _returned, first);
        }
        return table.RowCount > rows;
    }

    /// <summary>Keeps the list the committed tick ended with. An island that left it during the tick is free for another use.</summary>
    public void Keep()
    {
        foreach (var island in _left) Free(island);
        _left.Clear();
        _committed.Clear();
        foreach (var island in _stored)
        {
            island.Committed = true;
            _committed.Add(island);
        }
    }

    /// <summary>Puts back the last committed tick's list; an island the discarded tick stored itself is free for another use.</summary>
    public void Discard()
    {
        foreach (var island in _stored)
        {
            foreach (var resting in island.Bodies) resting.Body.Resting = null;
            if (!island.Committed) Free(island);
        }
        foreach (var island in _left) if (!island.Committed) Free(island);
        _left.Clear();
        _stored.Clear();
        _stored.AddRange(_committed);
        Changes++;
    }

    private void Free(RestingIsland island)
    {
        island.Clear();
        _free.Add(island);
    }
}
