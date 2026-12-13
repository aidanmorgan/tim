using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The solver kernel test interface's row-source override (testing guidance, defined interfaces; story ENGINE-ROW-KERNEL
/// planning input (9)), a test builder: it sets a declaration's L2S record in every substep from a named one, or withholds it at named
/// substeps, in the list of L2S records a test hands to L4's <see cref="RowSourceAssembly"/>, so a test reaches a source that stops
/// emitting, which no delivered source does. No Run needs it, so it lives with the tests, never in production.</summary>
internal sealed class RowSourceOverride
{
    private readonly List<(RowSourceRecord Record, LedgerConsumer[] Consumers, int From)> _set = [];
    private readonly List<(RowSourceStep Step, uint Declaration, int Substep)> _withheld = [];

    /// <summary>Sets <paramref name="record"/>, with its consumer set <paramref name="consumers"/>, as its declaration's record in every
    /// substep from <paramref name="from"/> on.</summary>
    public void Set(RowSourceRecord record, int from = 0, LedgerConsumer[]? consumers = null) => _set.Add((record, consumers ?? [], from));

    /// <summary>Withholds the record of <paramref name="declaration"/> (of <paramref name="step"/>) at <paramref name="substep"/>.</summary>
    public void Withhold(RowSourceStep step, uint declaration, int substep) => _withheld.Add((step, declaration, substep));

    /// <summary>Applies the override to substep <paramref name="substep"/>'s records: a set record replaces its declaration's record or
    /// joins them, its consumer set appended to <paramref name="consumers"/>; a withheld declaration's record is removed.</summary>
    public void Apply(int substep, List<RowSourceRecord> records, List<LedgerConsumer> consumers)
    {
        foreach (var (set, setConsumers, from) in _set)
        {
            if (substep < from) continue;
            var record = set with { ConsumerStart = consumers.Count, ConsumerCount = setConsumers.Length };
            consumers.AddRange(setConsumers);
            var at = records.FindIndex(x => x.Step == record.Step && x.Declaration == record.Declaration && x.RowIndex == record.RowIndex);
            if (at >= 0) records[at] = record; else records.Add(record);
        }
        foreach (var (step, declaration, at) in _withheld)
            if (at == substep) records.RemoveAll(x => x.Step == step && x.Declaration == declaration);
    }
}
