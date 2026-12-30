namespace CuriousContraptions.Simulation.Rows;

/// <summary>The drive ledger's payers across a tick (Multi-Domain §1, drive request and drive ledger). A drive's request is split over
/// the sources whose supply route to it is closed this tick, one request lane per source (<see cref="DriveRequest.Split"/>); each lane's
/// grant is its share of that source's reservation. Each substep's payer table is opened before L2S from the tick's state: every energy
/// store a store payer, in store-handle order, so a store's payer index is its store handle (the index an L2S consumer set and a release
/// row name); then one grant payer per granted lane, in (drive source, electrical source) order, holding its substep share
/// G_sub = grant/N. After L4 each drive row's consumer set is its lanes' grant payers, each with its substep share as its energy, so L4
/// caps the row by the shares' sum and L8's one charge splits its debit over its sources independent of order; a drive with no lane this
/// tick has none. A drive whose closed route reaches a powered store node (ENGINE-SUPPLY-DEMAND D1) also names that store as its row's
/// store payer, so L4 offers it its balance share B_share beside its lanes; a drive with neither has no active row. An unspent share is
/// not carried. A drive is keyed by its row's source handle in the <c>Drives</c> table, never by its row's slot; a source by its index in
/// the admitted source table; a store by its store handle.</summary>
internal sealed class LedgerProvision
{
    /// <summary>One request lane and its grant for the tick (J).</summary>
    private readonly record struct Lane(ulong Drive, int Source, float Grant);

    /// <summary>The tick's lanes in (drive source, electrical source) order, which is also the order of their payers.</summary>
    private readonly List<Lane> _lanes = [];
    private readonly Dictionary<ulong, int> _stores = [];
    /// <summary>The first lane's payer in the open substep; the other lanes' follow it.</summary>
    private int _firstPayer;

    /// <summary>Starts a tick: forgets the previous tick's grants and store payers.</summary>
    public void BeginTick()
    {
        _lanes.Clear();
        _stores.Clear();
    }

    /// <summary>Sets the grant (J) of drive <paramref name="drive"/>'s request lane on source <paramref name="source"/> for this tick:
    /// that lane's share of the source's reservation.</summary>
    public void Grant(ulong drive, int source, float grant)
    {
        var at = LaneFrom(drive, source);
        var lane = new Lane(drive, source, grant);
        if (IsLane(at, drive, source)) _lanes[at] = lane;
        else _lanes.Insert(at, lane);
    }

    /// <summary>The place of the first lane that is not before (<paramref name="drive"/>, <paramref name="source"/>), found by
    /// halving.</summary>
    private int LaneFrom(ulong drive, int source)
    {
        var (low, high) = (0, _lanes.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            var lane = _lanes[middle];
            if (lane.Drive < drive || (lane.Drive == drive && lane.Source < source)) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private bool IsLane(int lane, ulong drive, int source) =>
        lane < _lanes.Count && _lanes[lane].Drive == drive && _lanes[lane].Source == source;

    /// <summary>Names store handle <paramref name="store"/>, the store of the powered store node drive <paramref name="drive"/>'s
    /// closed route reaches this tick (<see cref="CuriousContraptions.Gpu.PhysicsTickInputs.DriveStores"/>), as its row's store payer.</summary>
    public void Store(ulong drive, int store) => _stores[drive] = store;

    /// <summary>Opens a substep's payer table in <paramref name="payers"/>: the stores' balances and capacities (J) in store-handle order,
    /// then each granted lane's substep share of a tick of <paramref name="substeps"/> substeps.</summary>
    public void Open(LedgerPayers payers, ReadOnlySpan<float> balances, ReadOnlySpan<float> capacities, int substeps)
    {
        if (balances.Length != capacities.Length) throw new ArgumentException("Every store needs a balance and a capacity.");
        payers.Clear();
        for (var store = 0; store < balances.Length; store++) payers.AddStore(balances[store], capacities[store]);
        _firstPayer = balances.Length;
        foreach (var lane in _lanes) payers.AddGrant(LedgerPayers.SubstepGrant(lane.Grant, substeps));
    }

    /// <summary>L4: gives each drive row its lanes' grant payers as its consumer set, each with the share it holds this substep, and
    /// its tick's store payer, if it has one (a store's payer index is its store handle).</summary>
    public void Assign(RowTable table, LedgerPayers payers)
    {
        foreach (var r in table.Rows)
        {
            if (table.Key[r].Family != RowFamily.DriveRow) continue;
            var drive = table.Key[r].Source;
            if (_stores.TryGetValue(drive, out var store)) table.StorePayer[r] = store;
            for (var lane = LaneFrom(drive, 0); lane < _lanes.Count && _lanes[lane].Drive == drive; lane++)
                table.AddConsumer(r, LanePayer(lane), payers.Amount[LanePayer(lane)]);
        }
    }

    /// <summary>The payer handle of consumer <paramref name="drive"/>'s lane on source <paramref name="source"/> in the open substep; −1
    /// when it has no lane this tick.</summary>
    public int Payer(ulong drive, int source)
    {
        var lane = LaneFrom(drive, source);
        return IsLane(lane, drive, source) ? LanePayer(lane) : -1;
    }

    /// <summary>The open substep's lane count; <see cref="LaneSource"/> and <see cref="LanePayer"/> read each lane in payer order.</summary>
    public int LaneCount => _lanes.Count;

    /// <summary>Lane <paramref name="lane"/>'s paying source, its index in the admitted source table.</summary>
    public int LaneSource(int lane) => _lanes[lane].Source;

    /// <summary>Lane <paramref name="lane"/>'s payer handle in the open substep.</summary>
    public int LanePayer(int lane) => _firstPayer + lane;
}
