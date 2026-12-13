using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>What a drive-ledger payer is (Multi-Domain §1, drive ledger): a consumer's tick grant from its request lane, or an energy
/// store's balance.</summary>
internal enum LedgerPayerKind : byte
{
    Grant,
    Store,
}

/// <summary>The drive ledger's payers in one substep (Multi-Domain §1, drive ledger): each payer's kind, the amount it holds for the
/// substep (a grant's substep share G_sub, a store's balance), a store's capacity (its minimum payable work and inertness), the shares
/// L4 reserved from it (<see cref="Reserved"/>) and what L8 debited (<see cref="Debited"/>). A payer's index is its handle in the
/// substep; stores are added in store-handle order, the order the ledger takes them.</summary>
internal sealed class LedgerPayers
{
    public int Count;
    public LedgerPayerKind[] Kind = [];
    public float[] Amount = [], Capacity = [], Reserved = [], Debited = [];

    public void Clear() => Count = 0;

    /// <summary>Adds a grant payer holding the substep share <paramref name="substepShare"/> (J).</summary>
    public int AddGrant(float substepShare) => Add(LedgerPayerKind.Grant, substepShare, 0f);

    /// <summary>Adds a store payer of capacity <paramref name="capacity"/> holding <paramref name="balance"/> (J).</summary>
    public int AddStore(float balance, float capacity) => Add(LedgerPayerKind.Store, balance, capacity);

    private int Add(LedgerPayerKind kind, float amount, float capacity)
    {
        var p = Count++;
        Grow(ref Kind, Count); Grow(ref Amount, Count); Grow(ref Capacity, Count); Grow(ref Reserved, Count); Grow(ref Debited, Count);
        Kind[p] = kind; Amount[p] = amount; Capacity[p] = capacity; Reserved[p] = 0f; Debited[p] = 0f;
        return p;
    }

    /// <summary>Whether payer <paramref name="p"/> delivers with <paramref name="left"/> still unreserved: a grant with a positive share;
    /// a store that passes the payable test (<see cref="StorePayable.Payable"/>).</summary>
    public bool Delivers(int p, float left) => Kind[p] == LedgerPayerKind.Grant ? left > 0f : StorePayable.Payable(left, Capacity[p]);

    /// <summary>A consumer's substep share of its tick grant (Multi-Domain §1, drive ledger): G_sub = min(grant/N, G_rem), N the
    /// substeps per tick and G_rem the grant less the work debited from it this tick, never negative; an unspent share is not carried.</summary>
    public static float SubstepGrant(float grant, int substeps, float debitedThisTick) =>
        MathF.Min(grant / substeps, MathF.Max(0f, grant - debitedThisTick));

    private float[] _pool = [], _excess = [];

    /// <summary>L8's scratch column of each payer's unreserved amount, reused between substeps.</summary>
    public Span<float> Pool() { Grow(ref _pool, Count); return _pool.AsSpan(0, Count); }

    /// <summary>L8's scratch column of each payer's stopped rows' summed excess, reused between substeps.</summary>
    public Span<float> Excess() { Grow(ref _excess, Count); return _excess.AsSpan(0, Count); }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }
}

/// <summary>A drive's request lane on the source reservation (Multi-Domain §1, drive request): an enabled drive requests its rated power
/// × dt in every tick whatever its target speed, P_rated = min(F_max, P_max / v_max)·(v_max + ε_v), as one lane of
/// <c>ElectricalSupply.Reserve</c>'s one proportional rule; its grant is that lane's share and is spent across the tick's substeps.</summary>
internal static class DriveRequest
{
    /// <summary>P_rated (W) for force or torque cap <paramref name="effort"/>, power rating <paramref name="power"/> (+∞ without one)
    /// and declared maximum speed <paramref name="maxSpeed"/>.</summary>
    public static float RatedPower(float effort, float power, float maxSpeed) =>
        MathF.Min(effort, power / maxSpeed) * (maxSpeed + DriveLedger.DriveResidual);

    /// <summary>The lane's request for a tick of <paramref name="dt"/> s: P_rated × dt (J).</summary>
    public static float Request(float effort, float power, float maxSpeed, float dt) => RatedPower(effort, power, maxSpeed) * dt;

    /// <summary>Splits a drive's tick request (J) over its closed sources (Multi-Domain §1, drive request): <paramref name="sources"/>,
    /// the ascending source indices whose route to the drive is closed this tick, each lane taking
    /// <paramref name="request"/> × P_s / Σ P in proportion to its source's rated power P_s (<paramref name="ratedPower"/>, indexed by
    /// source, every value positive as admission requires). Writes one lane per source, in source order.</summary>
    public static void Split(float request, ReadOnlySpan<int> sources, ReadOnlySpan<float> ratedPower, Span<float> lanes)
    {
        if (lanes.Length != sources.Length) throw new ArgumentException("One request lane per closed source.");
        var total = 0f;
        foreach (var source in sources) total += ratedPower[source];
        for (var k = 0; k < sources.Length; k++) lanes[k] = request * (ratedPower[sources[k]] / total);
    }
}
