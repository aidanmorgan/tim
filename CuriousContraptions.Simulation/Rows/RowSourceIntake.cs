using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The L2S steps of Physics Core §4 step 1 that write row-source records, in that step's order: a row source's source handle
/// starts with its step's place. Each step reads one declaration table, so a step and a declaration handle name the emitting
/// declaration and its L1 table.</summary>
internal enum RowSourceStep : byte
{
    Gas,
    Liquid,
    Granular,
    Airflow,
}

/// <summary>One L2S row-source record (Physics Core §5.5; layer model, L2S <c>RowSource</c>): a <c>Declared(k, c, v_T)</c> row on up to
/// two dynamic bodies' (body handle, linear and angular Jacobian) entries, its position error C, its bound, and the emitting
/// declaration (its L2S step and L1 handle) with that declaration's own row index. The bound is <c>Fixed</c> {lo, hi}, or
/// <c>BudgetResolved</c> one-sided on the side of <see cref="BoundSide"/> (<see cref="BoxSide.Upper"/> bounds λ above,
/// <see cref="BoxSide.Lower"/> below) at its effort limit, the other
/// side open, which L4 resolves under the drive ledger with its consumer set (Multi-Domain §4: one consumer per driving source, its
/// payer and the energy its allocation carries), a start and a count into the substep's consumer column written beside the records.</summary>
internal readonly record struct RowSourceRecord(RowSourceStep Step, uint Declaration, int RowIndex, int Entries,
    uint BodyA, Vector3 LinearA, Vector3 AngularA, uint BodyB, Vector3 LinearB, Vector3 AngularB,
    float Error, float Stiffness, float Damping, float TargetSpeed, RowBoundKind Bound, float Lower, float Upper, float EffortLimit,
    BoxSide BoundSide, int ConsumerStart = 0, int ConsumerCount = 0)
{
    /// <summary>The source handle of the canonical row order: the L2S step's place, then the declaration's L1 handle.</summary>
    public ulong Source => ((ulong)Step << 32) | Declaration;
}

/// <summary>L4's intake of L2S row sources (Physics Core §5.5, §8 canonical row order): each record whose hk + c is positive becomes one
/// <c>Declared</c> row in Push and Relax, table <c>RowSources</c>, its order key the record's source handle and row index, its warm key
/// the emitting declaration and that row index, never the record's slot, so the rows of other sources and a source that emits nothing
/// in a substep move no row's warm state; its consumer set, read from <c>consumers</c>, becomes the row's. A record with hk + c = 0
/// adds no row. Its entries take the one body rule (<see cref="BodyEntries"/>): only a dynamic body, one in the substep's body table,
/// gets an entry.</summary>
internal static class RowSourceAssembly
{
    private const RowPasses Passes = RowPasses.Push | RowPasses.Relax;

    public static void Add(RowTable table, RowBodyTable bodies, in RowSourceRecord record, ReadOnlySpan<LedgerConsumer> consumers,
        float step)
    {
        if (record.Bound == RowBoundKind.BudgetResolved && record.BoundSide == BoxSide.Free)
            throw new ArgumentException("A BudgetResolved row source must name its bounded side, Upper or Lower.", nameof(record));
        if (!(step * record.Stiffness + record.Damping > 0f)) return;
        var r = table.Add(new(RowFamily.DeclaredRow, RowSourceTable.RowSources, record.Source, 0, record.RowIndex, 0),
            new(RowSourceTable.RowSources, record.Source, 0, record.RowIndex, 0), RowSoftness.Declared, record.Bound, Passes);
        if (record.Entries > 0) BodyEntries.Add(table, bodies, record.BodyA, record.LinearA, record.AngularA);
        if (record.Entries > 1) BodyEntries.Add(table, bodies, record.BodyB, record.LinearB, record.AngularB);
        table.Error[r] = record.Error;
        table.Stiffness[r] = record.Stiffness; table.Damping[r] = record.Damping;
        table.TargetPush[r] = table.TargetRelax[r] = record.TargetSpeed;
        foreach (var consumer in consumers.Slice(record.ConsumerStart, record.ConsumerCount))
            table.AddConsumer(consumer.Payer, consumer.Energy);
        if (record.Bound == RowBoundKind.BudgetResolved)
        {
            table.EffortLimit[r] = record.EffortLimit;
            table.Side[r] = BudgetSide.TargetSide;
            table.Lower[r] = record.BoundSide == BoxSide.Lower ? -record.EffortLimit : float.NegativeInfinity;
            table.Upper[r] = record.BoundSide == BoxSide.Upper ? record.EffortLimit : float.PositiveInfinity;
            return;
        }
        table.Lower[r] = record.Lower; table.Upper[r] = record.Upper;
    }
}
