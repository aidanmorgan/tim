using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The dynamic bodies L5 partitions, by handle in ascending order: each body's inverse mass, world principal frame, inverse
/// principal moments, current velocity (after the substep's loads) and substep-start velocity (before them). L5 reads it and S writes
/// velocities back from the kernel's Δv; L7's restitution energy cap reads the start velocity and the gravity work.</summary>
internal sealed class RowBodyTable
{
    public int Count;
    public uint[] Handle = [];
    public float[] InverseMass = [];
    public Quaternion[] PrincipalFrame = [];
    public Vector3[] InverseMoments = [], Velocity = [], Spin = [], StartVelocity = [], StartSpin = [];
    /// <summary>Each body's gravity work over the substep's displacement, m·g·Δx (J): 0 at L4, where nothing has moved, and written by
    /// L7 once it has integrated the substep's positions, before PostBounce, whose energy cap reads it.</summary>
    public float[] GravityWork = [];
    /// <summary>L5's sleep state of each body (ENGINE-ISLANDS-SLEEP, <see cref="IslandSleep"/>): whether it is asleep, its sleep
    /// substeps (awake: a full window's while it is quiet, else its running window's, fewer; asleep: 0 until its delivered magnitudes are recorded, then 1), its recorded net
    /// L2S force and torque (awake: last substep's; asleep: its last awake substep's), and whether a typed wake request or D8's row rule
    /// names it this substep. 0, awake and unnamed for a body added without them.</summary>
    public bool[] Asleep = [], WakeRequested = [];
    public int[] SleepSubsteps = [];
    public Vector3[] SleepForce = [], SleepTorque = [];
    /// <summary>Each awake body's running rest window; empty while asleep.</summary>
    public RestWindow[] Window = [];
    /// <summary>Each body's recorded source deliveries (the number of continuous-source deliveries that loaded it in its last substep)
    /// and, asleep, the delivered impulse and moment magnitudes recorded at its first substep asleep (0 while awake).</summary>
    public uint[] SleepDeliveries = [];
    public float[] SleepDeliveredImpulse = [], SleepDeliveredMoment = [];
    /// <summary>This substep's source deliveries to each body and the magnitudes of their summed impulse and moment, which L5 compares
    /// against the recorded ones.</summary>
    public uint[] Deliveries = [];
    public float[] DeliveredImpulse = [], DeliveredMoment = [];
    /// <summary>Each body's load-change scales (seam contract 2): m·g_ref (N) and m·g_ref·r_body (N·m), g_ref = max(|g|, 9.81 m/s²)
    /// and r_body its bounding radius about its centre of mass.</summary>
    public float[] LoadScale = [], TorqueScale = [];
    /// <summary>Per handle, the index its body was last added at; it counts only while that body stands there.</summary>
    private int[] _indexOf = [];

    public void Clear() => Count = 0;

    /// <summary>Adds a body: <paramref name="velocity"/> and <paramref name="spin"/> after the substep's loads, and
    /// <paramref name="startVelocity"/> and <paramref name="startSpin"/> at the substep's start before them (equal to the former when
    /// no load acts).</summary>
    public int Add(uint handle, float inverseMass, Quaternion principalFrame, Vector3 inverseMoments, Vector3 velocity, Vector3 spin,
        Vector3 startVelocity, Vector3 startSpin)
    {
        if (Count > 0 && Handle[Count - 1] >= handle) throw new ArgumentException("Row bodies are added in ascending handle order.");
        var i = Count++;
        if (Handle.Length < Count) EachColumn(new GrowColumns(Count));
        new GrowColumns((int)handle + 1).Take(ref _indexOf, 1);
        _indexOf[handle] = i;
        Handle[i] = handle; InverseMass[i] = inverseMass; PrincipalFrame[i] = principalFrame; InverseMoments[i] = inverseMoments;
        Velocity[i] = velocity; Spin[i] = spin; StartVelocity[i] = startVelocity; StartSpin[i] = startSpin; GravityWork[i] = 0f;
        Asleep[i] = false; WakeRequested[i] = false; SleepSubsteps[i] = 0; SleepForce[i] = SleepTorque[i] = Vector3.Zero;
        Window[i] = default; LoadScale[i] = TorqueScale[i] = 0f;
        SleepDeliveries[i] = Deliveries[i] = 0;
        SleepDeliveredImpulse[i] = SleepDeliveredMoment[i] = DeliveredImpulse[i] = DeliveredMoment[i] = 0f;
        return i;
    }

    /// <summary>Sets body <paramref name="i"/>'s sleep state as the engine carries it (the world body record's sleep lanes) and its
    /// load-change scales; <see cref="WakeRequests.Mark"/> sets its wake request.</summary>
    public void SetSleep(int i, bool asleep, int substeps, Vector3 force, Vector3 torque, RestWindow window, float loadScale, float torqueScale)
    {
        Asleep[i] = asleep; SleepSubsteps[i] = substeps; SleepForce[i] = force; SleepTorque[i] = torque;
        Window[i] = window; LoadScale[i] = loadScale; TorqueScale[i] = torqueScale;
    }

    /// <summary>Sets body <paramref name="i"/>'s recorded source deliveries and delivered magnitudes as the engine carries them, and
    /// this substep's measured ones.</summary>
    public void SetDeliveries(int i, uint recorded, float recordedImpulse, float recordedMoment, uint deliveries, float impulse,
        float moment)
    {
        SleepDeliveries[i] = recorded; SleepDeliveredImpulse[i] = recordedImpulse; SleepDeliveredMoment[i] = recordedMoment;
        Deliveries[i] = deliveries; DeliveredImpulse[i] = impulse; DeliveredMoment[i] = moment;
    }

    /// <summary>The index of <paramref name="handle"/>, or −1 for a body that is not dynamic.</summary>
    public int IndexOf(uint handle)
    {
        if (handle >= (uint)_indexOf.Length) return -1;
        var i = _indexOf[handle];
        return i < Count && Handle[i] == handle ? i : -1;
    }

    /// <summary>The world inverse inertia of body <paramref name="i"/> applied to a torque impulse: Σ_k a_k I_k⁻¹ (a_k · τ) over its
    /// world principal axes (a 0 inverse moment declaring an infinite inertia about that axis).</summary>
    public Vector3 InverseInertia(int i, Vector3 torque)
    {
        var frame = PrincipalFrame[i]; var inverse = InverseMoments[i];
        var x = Vector3.Transform(Vector3.UnitX, frame); var y = Vector3.Transform(Vector3.UnitY, frame);
        var z = Vector3.Transform(Vector3.UnitZ, frame);
        return x * (inverse.X * Vector3.Dot(x, torque)) + y * (inverse.Y * Vector3.Dot(y, torque)) + z * (inverse.Z * Vector3.Dot(z, torque));
    }

    /// <summary>Body <paramref name="i"/>'s kinetic energy at (<paramref name="velocity"/>, <paramref name="spin"/>), ½m|v|² + ½Σ_k I_k
    /// (a_k·ω)², over the axes of finite inertia (an infinite moment's spin no row can change, so no energy cap reads it).</summary>
    public float Kinetic(int i, Vector3 velocity, Vector3 spin) => .5f * (velocity.LengthSquared() / InverseMass[i] + Rotational(i, spin, spin));

    /// <summary>Σ_k I_k (a_k·a)(a_k·b) over body <paramref name="i"/>'s axes of finite inertia: twice the rotational energy when a = b,
    /// the cross term of a rotational energy's expansion otherwise.</summary>
    public float Rotational(int i, Vector3 a, Vector3 b)
    {
        var frame = PrincipalFrame[i]; var inverse = InverseMoments[i];
        var sum = 0f;
        for (var k = 0; k < 3; k++)
        {
            var moment = k == 0 ? inverse.X : k == 1 ? inverse.Y : inverse.Z;
            if (!(moment > 0f)) continue;
            var axis = Vector3.Transform(k == 0 ? Vector3.UnitX : k == 1 ? Vector3.UnitY : Vector3.UnitZ, frame);
            sum += Vector3.Dot(axis, a) * Vector3.Dot(axis, b) / moment;
        }
        return sum;
    }

    /// <summary>A copy that shares nothing with this table (the solver kernel's test interface).</summary>
    public RowBodyTable Copy()
    {
        var copy = (RowBodyTable)MemberwiseClone();
        copy.EachColumn(new CloneColumns());
        new CloneColumns().Take(ref copy._indexOf, 1);
        return copy;
    }

    private void EachColumn<TStep>(TStep step) where TStep : struct, IColumnStep
    {
        step.Take(ref Handle, 1); step.Take(ref InverseMass, 1); step.Take(ref PrincipalFrame, 1); step.Take(ref InverseMoments, 1);
        step.Take(ref Velocity, 1); step.Take(ref Spin, 1); step.Take(ref StartVelocity, 1); step.Take(ref StartSpin, 1);
        step.Take(ref GravityWork, 1); step.Take(ref Asleep, 1); step.Take(ref WakeRequested, 1); step.Take(ref SleepSubsteps, 1);
        step.Take(ref SleepForce, 1); step.Take(ref SleepTorque, 1); step.Take(ref Window, 1); step.Take(ref LoadScale, 1);
        step.Take(ref TorqueScale, 1); step.Take(ref SleepDeliveries, 1); step.Take(ref SleepDeliveredImpulse, 1);
        step.Take(ref SleepDeliveredMoment, 1); step.Take(ref Deliveries, 1); step.Take(ref DeliveredImpulse, 1);
        step.Take(ref DeliveredMoment, 1);
    }
}

/// <summary>What one pass's views start from, per body-table index and per table row, set by S before it builds a pass's views: the
/// bodies' pass-start velocities; each sweep row's start impulse (already in those velocities; null for none); each box row's total
/// over the substep's earlier passes after Push (null for none); and each exact row's warm activity and bound side.</summary>
internal sealed class RowPassState
{
    public Vector3[] Velocity = [], Spin = [];
    public float[]? StartImpulse, EarlierImpulse;
    public bool[] Active = [];
    public BoxSide[] Side = [];
}

/// <summary>L5 (Physics Core §5.3, layer model): one union-find over the active rows' dynamic bodies into components, static bodies
/// left unmerged; then the sleep rule (<see cref="IslandSleep"/>) over those components. The awake components that hold rows are the
/// islands, in the order of their lowest dynamic body handle, each island's rows in the canonical row order; a sleeping component's
/// rows are listed apart (<see cref="RowAsleep"/>) and solved by no pass. It also builds the view of any set of bodies and rows (an
/// island, or an L7 restitution group) for one pass.</summary>
internal sealed class IslandPartition
{
    private int[] _parent = [];
    private bool[] _hasRow = [], _awake = [], _quiet = [], _held = [];
    private int[] _islandOf = [], _islandRoot = [], _root = [];
    public int IslandCount;
    /// <summary>Whether each table row belongs to a sleeping component this substep (its bodies asleep, the row solved by no pass).</summary>
    public bool[] RowAsleep = [];
    /// <summary>Island i's bodies (indices into the body table, ascending) and rows (table rows, canonical order).</summary>
    public int[] BodyStart = [], BodyCount = [], RowStart = [], RowCount = [];
    public int[] Bodies = [], Rows = [];
    private int[] _local = [], _viewRow = [], _viewStamp = [];
    private int _stamp;
    private readonly List<RowView> _views = [];

    /// <summary>What the last partition was made from: the table and how often its rows had changed, how often the stored islands had
    /// (<see cref="NoStoredIslands"/> without any), the bodies, and which of them slept.</summary>
    private RowTable? _seenTable;
    private int _seenRows, _seenStored, _seenCount;
    private uint[] _seenBodies = [];
    private bool[] _seenAsleep = [];
    private const int NoStoredIslands = -1;

    /// <summary>The view of <paramref name="island"/>, built for Push and kept for Relax.</summary>
    public RowView ViewOf(int island)
    {
        while (_views.Count <= island) _views.Add(new());
        return _views[island];
    }

    public ReadOnlySpan<int> IslandBodies(int island) => Bodies.AsSpan(BodyStart[island], BodyCount[island]);
    public ReadOnlySpan<int> IslandRows(int island) => Rows.AsSpan(RowStart[island], RowCount[island]);

    /// <summary>The root body of the component body <paramref name="body"/> belonged to at the last partition, both body-table indices.</summary>
    public int RootOf(int body) => _root[body];

    /// <summary>Partitions <paramref name="table"/>'s rows over <paramref name="bodies"/> and applies the sleep rule for a substep of
    /// <paramref name="step"/> s; a body without a row, or asleep, is in no island the kernel solves. The table must be sorted
    /// (<see cref="RowTable.Sort"/>). Each stored island of <paramref name="resting"/> joins as one whole component before any row is
    /// read, a driven surface's source bodies included, and one that the sleep rule wakes returns its rows to the table.</summary>
    /// <remarks>The components stay as they are while the rows, the bodies and the stored islands do, and the islands while the sleepers
    /// do too.</remarks>
    public void Partition(RowTable table, RowBodyTable bodies, float step, RestingIslands? resting = null)
    {
        var n = bodies.Count;
        Grow(ref _parent, n); Grow(ref _islandOf, n); Grow(ref _islandRoot, n); Grow(ref _root, n);
        Grow(ref _awake, n); Grow(ref _quiet, n); Grow(ref _held, n); Grow(ref _hasRow, n);
        var changed = ComponentsChanged(table, bodies, resting);
        if (changed) Join(table, bodies, resting, n);
        IslandSleep.Settle(table, bodies, _root.AsSpan(0, n), step, _awake.AsSpan(0, n), _quiet.AsSpan(0, n), _held.AsSpan(0, n));
        if (resting is not null && resting.ReturnWoken(bodies)) { table.Sort(); changed = true; }
        if (SleepersChanged(bodies) || changed) MakeIslands(table, bodies, n);
    }

    /// <summary>Whether the last partition's components may not hold any more; notes what this one is made from.</summary>
    private bool ComponentsChanged(RowTable table, RowBodyTable bodies, RestingIslands? resting)
    {
        var handles = bodies.Handle.AsSpan(0, bodies.Count);
        var stored = resting?.Changes ?? NoStoredIslands;
        if (_seenTable == table && _seenRows == table.Changes && _seenStored == stored && _seenBodies.AsSpan(0, _seenCount).SequenceEqual(handles))
            return false;
        (_seenTable, _seenRows, _seenStored, _seenCount) = (table, table.Changes, stored, bodies.Count);
        Grow(ref _seenBodies, _seenCount); Grow(ref _seenAsleep, _seenCount);
        handles.CopyTo(_seenBodies);
        return true;
    }

    /// <summary>Whether other bodies sleep than at the last partition; notes those that do now. The bodies are the ones
    /// <see cref="ComponentsChanged"/> has noted.</summary>
    private bool SleepersChanged(RowBodyTable bodies)
    {
        var asleep = bodies.Asleep.AsSpan(0, bodies.Count);
        if (_seenAsleep.AsSpan(0, bodies.Count).SequenceEqual(asleep)) return false;
        asleep.CopyTo(_seenAsleep);
        return true;
    }

    private void Join(RowTable table, RowBodyTable bodies, RestingIslands? resting, int n)
    {
        for (var i = 0; i < n; i++) _parent[i] = i;
        if (resting is not null)
            foreach (var island in resting.Stored)
                for (var k = 1; k < island.Bodies.Count; k++)
                    Union(island.Bodies[0].Body.DynamicIndex, island.Bodies[k].Body.DynamicIndex);
        foreach (var r in table.Rows)
        {
            var key = table.CoSolveKey(r);
            if (key.Length == 0) continue;
            var first = bodies.IndexOf(key[0]);
            for (var k = 1; k < key.Length; k++) Union(first, bodies.IndexOf(key[k]));
        }
        for (var i = 0; i < n; i++) _root[i] = Find(i);
    }

    /// <summary>Lists the islands in the order of their lowest dynamic body handle: the body table is in handle order, so the first body
    /// met of each root names its island. A sleeping component is no island: its rows are marked asleep.</summary>
    private void MakeIslands(RowTable table, RowBodyTable bodies, int n)
    {
        Grow(ref RowAsleep, table.SlotCount);
        IslandCount = 0;
        Array.Fill(_islandRoot, -1, 0, n);
        var hasRow = _hasRow.AsSpan(0, n);
        hasRow.Clear();
        foreach (var r in table.Rows)
        {
            var key = table.CoSolveKey(r);
            var asleep = key.Length > 0 && bodies.Asleep[bodies.IndexOf(key[0])];
            RowAsleep[r] = asleep;
            if (key.Length > 0 && !asleep) hasRow[_root[bodies.IndexOf(key[0])]] = true;
        }
        for (var i = 0; i < n; i++)
        {
            var root = _root[i];
            if (!hasRow[root]) { _islandOf[i] = -1; continue; }
            if (_islandRoot[root] < 0) _islandRoot[root] = IslandCount++;
            _islandOf[i] = _islandRoot[root];
        }
        Fill(table, bodies, n);
    }

    private void Fill(RowTable table, RowBodyTable bodies, int n)
    {
        Grow(ref BodyStart, IslandCount); Grow(ref BodyCount, IslandCount); Grow(ref RowStart, IslandCount); Grow(ref RowCount, IslandCount);
        Array.Clear(BodyCount, 0, IslandCount); Array.Clear(RowCount, 0, IslandCount);
        for (var i = 0; i < n; i++) if (_islandOf[i] >= 0) BodyCount[_islandOf[i]]++;
        foreach (var r in table.Rows)
        {
            var key = table.CoSolveKey(r);
            if (key.Length > 0 && !RowAsleep[r]) RowCount[_islandOf[bodies.IndexOf(key[0])]]++;
        }
        int bodyAt = 0, rowAt = 0;
        for (var island = 0; island < IslandCount; island++)
        {
            BodyStart[island] = bodyAt; bodyAt += BodyCount[island]; BodyCount[island] = 0;
            RowStart[island] = rowAt; rowAt += RowCount[island]; RowCount[island] = 0;
        }
        Grow(ref Bodies, bodyAt); Grow(ref Rows, rowAt);
        for (var i = 0; i < n; i++)
        {
            var island = _islandOf[i];
            if (island >= 0) Bodies[BodyStart[island] + BodyCount[island]++] = i;
        }
        for (var o = 0; o < table.RowCount; o++)
        {
            var r = table.Order[o];
            var key = table.CoSolveKey(r);
            if (key.Length == 0 || RowAsleep[r]) continue;
            var island = _islandOf[bodies.IndexOf(key[0])];
            Rows[RowStart[island] + RowCount[island]++] = r;
        }
    }

    private int Find(int x)
    {
        while (_parent[x] != x) { _parent[x] = _parent[_parent[x]]; x = _parent[x]; }
        return x;
    }

    private void Union(int a, int b)
    {
        a = Find(a); b = Find(b);
        if (a == b) return;
        if (a < b) _parent[b] = a; else _parent[a] = b;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    /// <summary>Builds the view of <paramref name="bodySet"/> (body-table indices, ascending) and <paramref name="rowSet"/> (table rows,
    /// canonical order) for <paramref name="pass"/>: the bodies at the pass-start velocities of <paramref name="state"/>, the rows with
    /// this pass's target, their bound, and the warm state, start and earlier impulses <paramref name="state"/> holds. Every
    /// row's dynamic bodies must lie in the body set, and a <c>Coulomb</c> row's normal rows in the row set.</summary>
    public void BuildView(RowTable table, RowBodyTable bodies, ReadOnlySpan<int> bodySet, ReadOnlySpan<int> rowSet, SolverPass pass,
        float step, RowView view, RowPassState state)
    {
        Grow(ref _local, bodies.Count); Grow(ref _viewRow, table.SlotCount); Grow(ref _viewStamp, table.SlotCount);
        _stamp++;
        int entries = 0, normals = 0;
        for (var k = 0; k < rowSet.Length; k++)
        {
            var r = rowSet[k];
            _viewRow[r] = k; _viewStamp[r] = _stamp;
            entries += table.EntryCount[r];
            if (table.Bound[r] == RowBoundKind.Coulomb) normals += table.NormalCount[r];
        }
        view.Reserve(bodySet.Length, rowSet.Length, entries, normals);
        view.Step = step;
        for (var k = 0; k < bodySet.Length; k++)
        {
            var i = bodySet[k];
            _local[i] = k;
            view.SetBody(k, bodies.Handle[i], bodies.InverseMass[i], bodies.PrincipalFrame[i], bodies.InverseMoments[i],
                state.Velocity[i], state.Spin[i]);
        }
        entries = normals = 0;
        for (var k = 0; k < rowSet.Length; k++)
        {
            SetRow(table, rowSet[k], pass, view, k, state);
            entries = SetEntries(table, bodies, rowSet[k], view, k, entries);
            normals = SetNormals(table, rowSet[k], view, k, normals);
        }
    }

    /// <summary>Gives <paramref name="island"/>'s view the targets of <paramref name="pass"/> and the start velocities, impulses, activity
    /// and sides of <paramref name="state"/>, and leaves the rows' entries, bounds and couplings as its last pass had them: for a pass
    /// over the same rows and bodies, as Relax is after Push.</summary>
    public void Restart(RowTable table, int island, SolverPass pass, RowPassState state)
    {
        var view = ViewOf(island); var rows = IslandRows(island); var bodies = IslandBodies(island);
        for (var k = 0; k < rows.Length; k++)
        {
            view.Target[k] = table.Target(rows[k], pass);
            view.WarmActive[k] = state.Active[rows[k]];
            view.WarmSide[k] = state.Side[rows[k]];
            view.StartImpulse[k] = state.StartImpulse?[rows[k]] ?? 0f;
        }
        for (var k = 0; k < bodies.Length; k++) (view.Velocity[k], view.Spin[k]) = (state.Velocity[bodies[k]], state.Spin[bodies[k]]);
    }

    /// <summary>Writes every value of table row <paramref name="r"/> into view row <paramref name="v"/>, so none stays from the view's
    /// last use.</summary>
    private static void SetRow(RowTable table, int r, SolverPass pass, RowView view, int v, RowPassState state)
    {
        view.Softness[v] = table.Softness[r]; view.Bound[v] = table.Bound[r]; view.PassMask[v] = table.PassMask[r];
        view.Target[v] = table.Target(r, pass);
        view.Error[v] = table.Error[r]; view.Stiffness[v] = table.Stiffness[r]; view.Damping[v] = table.Damping[r];
        view.Lower[v] = table.Lower[r]; view.Upper[v] = table.Upper[r]; view.Coefficient[v] = table.Coefficient[r];
        view.CoulombBlock[v] = table.CoulombBlock[r];
        view.Measure[v] = table.Measure[r]; view.PushCap[v] = table.PushCap[r];
        view.WarmActive[v] = state.Active[r];
        view.WarmSide[v] = state.Side[r];
        view.StartImpulse[v] = state.StartImpulse?[r] ?? 0f;
        view.EarlierImpulse[v] = state.EarlierImpulse?[r] ?? 0f;
    }

    /// <summary>Writes row <paramref name="r"/>'s entries from place <paramref name="at"/> on and returns the place after them.</summary>
    private int SetEntries(RowTable table, RowBodyTable bodies, int r, RowView view, int v, int at)
    {
        view.EntryStart[v] = at; view.EntryCount[v] = table.EntryCount[r];
        for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++, at++)
        {
            view.EntryBody[at] = _local[bodies.IndexOf(table.EntryBody[e])];
            view.EntryTranslation[at] = table.EntryTranslation[e];
            view.EntryAngular[at] = table.EntryAngular[e];
        }
        return at;
    }

    /// <summary>Writes a <c>Coulomb</c> row's normal rows, which the table names by its rows and the view by its own, from place
    /// <paramref name="at"/> on and returns the place after them; any other row has none in the view.</summary>
    private int SetNormals(RowTable table, int r, RowView view, int v, int at)
    {
        var count = table.Bound[r] == RowBoundKind.Coulomb ? table.NormalCount[r] : 0;
        view.NormalStart[v] = at; view.NormalCount[v] = count;
        for (var i = table.NormalStart[r]; i < table.NormalStart[r] + count; i++, at++)
        {
            view.NormalRows[at] = ViewRowOf(table.NormalRows[i]);
            view.NormalShare[at] = table.NormalShare[i];
        }
        return at;
    }

    /// <summary>The view row of <paramref name="tableRow"/> in the view being built.</summary>
    private int ViewRowOf(int tableRow)
    {
        if (_viewStamp[tableRow] == _stamp) return _viewRow[tableRow];
        throw new InvalidOperationException("A Coulomb row names a normal row outside its view.");
    }
}
