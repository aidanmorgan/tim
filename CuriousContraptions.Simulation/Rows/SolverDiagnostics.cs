namespace CuriousContraptions.Simulation.Rows;

/// <summary>One L6 <c>Solve(view, pass)</c> call: its substep, its pass, and the row and body counts of the island or restitution group
/// it solved, with how its exact solves ended (stops at the work cap, stalls and energy-certificate stops, Solver Annex stop rule).</summary>
internal readonly record struct SolveRecord(int Substep, SolverPass Pass, int Rows, int Bodies, int WorkCapStops, int Stalls,
    int CertificateStops);

/// <summary>One row's shortfall (the drive ledger's shortfall): the part of its debit its store or grant could not cover, in joules.</summary>
internal readonly record struct ShortfallRecord(int Substep, RowWarmKey Row, float Joules);

/// <summary>The solver diagnostics read (story ENGINE-ROW-KERNEL, solver diagnostics read; test interface only, never the production
/// read model, the wire or the presentation feed): one typed record per committed tick. Per substep: the L6 <c>Solve</c> calls of each
/// pass, the row and body count of each island and restitution group solved (their per-pass body counts summed over the substep are R5's
/// bodies solved per substep), the solves that stopped at the work cap, that stalled and that failed the energy certificate, and each
/// row's shortfall. Per tick: the largest residual left in a dependent equality set whose targets cannot all be met (over its linear rows in metres, over its angular rows in
/// radians), L3's candidate pairs and contacts produced (touching collider pairs), and the managed bytes allocated in the tick. The
/// recorder fills it as the tick runs and reuses its storage, so recording allocates nothing once its columns have grown; a later story
/// adds its own counters here.</summary>
internal sealed class SolverDiagnostics
{
    private SolveRecord[] _solves = new SolveRecord[64];
    private ShortfallRecord[] _shortfalls = new ShortfallRecord[8];
    private readonly long[] _visits = new long[Enum.GetValues<QueryUser>().Length];
    private readonly long[] _rowEntries = new long[Enum.GetValues<ContactRowKind>().Length];
    private readonly long[] _rowContacts = new long[Enum.GetValues<ContactRowKind>().Length];
    private int _solveCount, _shortfallCount, _substep;
    private long _allocatedAtStart;
    private bool _open;

    public int Substeps { get; private set; }
    public float ResidualMetres { get; private set; }
    public float ResidualRadians { get; private set; }
    /// <summary>The collider pairs whose contacts were searched this tick; a stored island's are not (Physics Core §5.3, life of an
    /// island).</summary>
    public long CandidatePairs { get; private set; }
    /// <summary>The worked contacts of the tick: the searched pairs found touching, not those of stored islands.</summary>
    public long ContactsProduced { get; private set; }
    /// <summary>The distances the tick's hollow pair searches measured, over its substeps (Hollow SDF Geometry §3).</summary>
    public long SurfaceDistances { get; private set; }
    /// <summary>The surface points the tick's region queries measured, over its substeps and its post-substep evaluation.</summary>
    public long RegionPoints { get; private set; }
    /// <summary>The surface points the tick's payload exit sweeps measured, for its release requests and its post-substep evaluation.</summary>
    public long ExitSweepPoints { get; private set; }
    /// <summary>The tick's dynamic-tree leaves reinserted because their margin box left their fat box (ENGINE-SPATIAL-QUERIES D4).</summary>
    public long Reinsertions { get; private set; }
    /// <summary>The rows that entered the row table's order in the tick and those that left it, over its substeps
    /// (<see cref="RowTable.Joined"/>, <see cref="RowTable.Left"/>).</summary>
    public long RowsJoined { get; private set; }
    public long RowsLeft { get; private set; }
    public long AllocatedBytes { get; private set; }
    public ReadOnlySpan<SolveRecord> Solves => _solves.AsSpan(0, _solveCount);
    public ReadOnlySpan<ShortfallRecord> Shortfalls => _shortfalls.AsSpan(0, _shortfallCount);

    /// <summary>The tick's collider visits (exact tests of tree candidates) by <paramref name="user"/>, over its substeps and its
    /// post-substep chamber and clearance evaluation (ENGINE-SPATIAL-QUERIES D13).</summary>
    public long Visits(QueryUser user) => _visits[(int)user];

    /// <summary>The tick's contact-row index entries of <paramref name="kind"/> read by contacts: the rows under each contact's two
    /// colliders (ENGINE-CONTACT-OBSERVATIONS C5, rows visited per contact).</summary>
    public long RowEntries(ContactRowKind kind) => _rowEntries[(int)kind];

    /// <summary>The tick's contacts delivered to rows of <paramref name="kind"/>, one per (contact, row) (ENGINE-CONTACT-OBSERVATIONS
    /// C5, contacts visited per row).</summary>
    public long RowContacts(ContactRowKind kind) => _rowContacts[(int)kind];

    /// <summary>The L6 calls of <paramref name="pass"/> in <paramref name="substep"/>.</summary>
    public int Calls(int substep, SolverPass pass)
    {
        var calls = 0;
        foreach (var solve in Solves) if (solve.Substep == substep && solve.Pass == pass) calls++;
        return calls;
    }

    /// <summary>The bodies solved in <paramref name="substep"/>: each solve's body count, summed over the substep's passes.</summary>
    public int BodiesSolved(int substep)
    {
        var bodies = 0;
        foreach (var solve in Solves) if (solve.Substep == substep) bodies += solve.Bodies;
        return bodies;
    }

    public int WorkCapStops(int substep)
    {
        var stops = 0;
        foreach (var solve in Solves) if (solve.Substep == substep) stops += solve.WorkCapStops;
        return stops;
    }

    public int Stalls(int substep)
    {
        var stalls = 0;
        foreach (var solve in Solves) if (solve.Substep == substep) stalls += solve.Stalls;
        return stalls;
    }

    public int CertificateStops(int substep)
    {
        var stops = 0;
        foreach (var solve in Solves) if (solve.Substep == substep) stops += solve.CertificateStops;
        return stops;
    }

    // ---- the recorder (the step scheduler's side) ----------------------------------------------------------------------------
    /// <summary>Opens a tick: clears every counter and marks the thread's allocation count.</summary>
    public void BeginTick()
    {
        _solveCount = 0; _shortfallCount = 0; _substep = -1; Substeps = 0;
        ResidualMetres = 0f; ResidualRadians = 0f; CandidatePairs = 0; ContactsProduced = 0; AllocatedBytes = 0;
        RowsJoined = 0; RowsLeft = 0; Reinsertions = 0; SurfaceDistances = 0; RegionPoints = 0; ExitSweepPoints = 0;
        Array.Clear(_visits);
        Array.Clear(_rowEntries); Array.Clear(_rowContacts);
        _open = true;
        _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
    }

    public void BeginSubstep()
    {
        RequireOpen();
        _substep++;
        Substeps = _substep + 1;
    }

    /// <summary>Adds one substep's rows that entered the table's order and that left it.</summary>
    public void RecordRows(int joined, int left)
    {
        RequireSubstep();
        RowsJoined += joined;
        RowsLeft += left;
    }

    /// <summary>Records one L6 call: its pass, the view it solved and the result it returned.</summary>
    public void RecordSolve(SolverPass pass, RowView view, KernelResult result)
    {
        RequireSubstep();
        if (_solveCount == _solves.Length) Array.Resize(ref _solves, 2 * _solves.Length);
        _solves[_solveCount++] = new(_substep, pass, view.RowCount, view.BodyCount, result.WorkCapStops, result.Stalls,
            result.CertificateStops);
        ResidualMetres = MathF.Max(ResidualMetres, result.ResidualMetres);
        ResidualRadians = MathF.Max(ResidualRadians, result.ResidualRadians);
    }

    public void RecordShortfall(RowWarmKey row, float joules)
    {
        RequireSubstep();
        if (_shortfallCount == _shortfalls.Length) Array.Resize(ref _shortfalls, 2 * _shortfalls.Length);
        _shortfalls[_shortfallCount++] = new(_substep, row, joules);
    }

    /// <summary>Adds one L3 pass's candidate pairs and contacts produced (touching collider pairs).</summary>
    public void RecordPairs(int candidatePairs, int contactsProduced)
    {
        RequireSubstep();
        CandidatePairs += candidatePairs;
        ContactsProduced += contactsProduced;
    }

    /// <summary>Adds <paramref name="visits"/> collider visits of <paramref name="user"/> to the tick (counted whenever the work runs,
    /// including the post-substep chamber evaluation after <see cref="EndTick"/>; the next <see cref="BeginTick"/> clears them).</summary>
    public void RecordVisits(QueryUser user, int visits) => _visits[(int)user] += visits;

    /// <summary>Adds one contact's reads of the contact-row index: <paramref name="entries"/> rows of <paramref name="kind"/> under its
    /// two colliders, <paramref name="delivered"/> of which it reached.</summary>
    public void RecordRowVisit(ContactRowKind kind, int entries, int delivered)
    {
        _rowEntries[(int)kind] += entries;
        _rowContacts[(int)kind] += delivered;
    }

    /// <summary>Adds one L3 pass's hollow surface distances.</summary>
    public void RecordSurfaceSearch(long distances) => SurfaceDistances += distances;

    /// <summary>Adds one region query's surface points.</summary>
    public void RecordRegionSweep(long points) => RegionPoints += points;

    /// <summary>Adds one payload exit sweep's surface points.</summary>
    public void RecordExitSweep(long points) => ExitSweepPoints += points;

    /// <summary>Counts one dynamic-tree reinsertion.</summary>
    public void RecordReinsertion() => Reinsertions++;

    /// <summary>Closes the tick: the managed bytes allocated since <see cref="BeginTick"/> on this thread.</summary>
    public void EndTick()
    {
        RequireOpen();
        AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart;
        _open = false;
    }

    private void RequireOpen()
    {
        if (!_open) throw new InvalidOperationException("The solver diagnostics tick is not open.");
    }

    private void RequireSubstep()
    {
        RequireOpen();
        if (_substep < 0) throw new InvalidOperationException("No substep is open in the solver diagnostics tick.");
    }
}
