namespace CuriousContraptions.Simulation.Rows;

/// <summary>The drive ledger's payers across a tick (Multi-Domain §1, drive request and drive ledger). A drive's request is split over
/// the sources whose supply route to it is closed this tick, one request lane per source (<see cref="DriveRequest.Split"/>); each lane's
/// grant is its share of that source's reservation. Each substep's payer table is opened before L2S from the tick's state: every energy
/// store a store payer, in store-handle order, so a store's payer index is its store handle (the index an L2S consumer set and a release
/// row name); then one grant payer per granted lane, in (drive source, electrical source) order, holding its substep share
/// G_sub = min(grant/N, G_rem). After L4 each drive row's consumer set is its lanes' grant payers, each with its substep share as its
/// energy, so L4 caps the row by the shares' sum and L8's one charge splits its debit over its sources independent of order; a drive
/// with no lane this tick has none, so L4 gives it no active row. After L8 each lane's debits join the tick's, so G_rem is the lane's
/// grant less the work debited from it this tick and an unspent share is not carried. A drive is keyed by its row's source handle in the
/// <c>Drives</c> table, never by its row's slot; a source by its index in the admitted source table.</summary>
internal sealed class LedgerProvision
{
    private readonly SortedDictionary<(ulong Drive, int Source), (float Grant, float Debited)> _lanes = [];
    private readonly Dictionary<(ulong Drive, int Source), int> _payers = [];
    private readonly List<(ulong Drive, int Source)> _order = [];

    /// <summary>Starts a tick: forgets the previous tick's grants and debits.</summary>
    public void BeginTick() => _lanes.Clear();

    /// <summary>Sets the grant (J) of drive <paramref name="drive"/>'s request lane on source <paramref name="source"/> for this tick:
    /// that lane's share of the source's reservation.</summary>
    public void Grant(ulong drive, int source, float grant) => _lanes[(drive, source)] = (grant, 0f);

    /// <summary>Opens a substep's payer table in <paramref name="payers"/>: the stores' balances and capacities (J) in store-handle order,
    /// then each granted lane's substep share of a tick of <paramref name="substeps"/> substeps.</summary>
    public void Open(LedgerPayers payers, ReadOnlySpan<float> balances, ReadOnlySpan<float> capacities, int substeps)
    {
        if (balances.Length != capacities.Length) throw new ArgumentException("Every store needs a balance and a capacity.");
        payers.Clear();
        _payers.Clear();
        for (var store = 0; store < balances.Length; store++) payers.AddStore(balances[store], capacities[store]);
        _order.Clear();
        _order.AddRange(_lanes.Keys);
        foreach (var lane in _order)
        {
            var (grant, debited) = _lanes[lane];
            _payers[lane] = payers.AddGrant(LedgerPayers.SubstepGrant(grant, substeps, debited));
        }
    }

    /// <summary>L4: gives each drive row its lanes' grant payers as its consumer set, each with the share it holds this substep.</summary>
    public void Assign(RowTable table, LedgerPayers payers)
    {
        for (var r = 0; r < table.Count; r++)
        {
            if (table.Key[r].Family != RowFamily.DriveRow) continue;
            var drive = table.Key[r].Source;
            foreach (var lane in _order)
                if (lane.Drive == drive)
                {
                    var payer = _payers[lane];
                    table.AddConsumer(r, payer, payers.Amount[payer]);
                }
        }
    }

    /// <summary>L8: adds each lane's grant payer's debit this substep to that lane's debits this tick.</summary>
    public void Settle(LedgerPayers payers)
    {
        foreach (var lane in _order)
        {
            var (grant, debited) = _lanes[lane];
            _lanes[lane] = (grant, debited + payers.Debited[_payers[lane]]);
        }
    }

    /// <summary>The payer handle of consumer <paramref name="drive"/>'s lane on source <paramref name="source"/> in the open substep; −1
    /// when it has no lane this tick.</summary>
    public int Payer(ulong drive, int source) => _payers.TryGetValue((drive, source), out var payer) ? payer : -1;

    /// <summary>The open substep's lane count; <see cref="LaneSource"/> and <see cref="LanePayer"/> read each lane in payer order.</summary>
    public int LaneCount => _order.Count;

    /// <summary>Lane <paramref name="lane"/>'s paying source, its index in the admitted source table.</summary>
    public int LaneSource(int lane) => _order[lane].Source;

    /// <summary>Lane <paramref name="lane"/>'s payer handle in the open substep.</summary>
    public int LanePayer(int lane) => _payers[_order[lane]];

    /// <summary>The work debited this tick from drive <paramref name="drive"/>'s lane on source <paramref name="source"/> (J).</summary>
    public float Debited(ulong drive, int source) => _lanes.TryGetValue((drive, source), out var state) ? state.Debited : 0f;
}
