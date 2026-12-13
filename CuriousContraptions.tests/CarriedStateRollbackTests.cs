using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The engine state the row path carries between substeps and ticks outside the world bytes (story ENGINE-ROW-KERNEL, sub-slice
/// A's discard and retry): the warm store (<see cref="RowWarmStore"/>), the capture reactions (<see cref="CaptureReactions"/>) and
/// the chamber departures (<see cref="ChamberDepartures"/>). Each keeps what a committed tick ended with and rolls a discarded
/// candidate back to it, so a retry starts from the committed world's own state; Reset forgets both. The device's commit and discard
/// call these with the switch (<c>DeviceDiscardRetryTests</c>); the shaft allowances keep and roll back with the airflow step.</summary>
public sealed class CarriedStateRollbackTests
{
    private static (RowTable Table, int Row, int Block) Rows()
    {
        var table = new RowTable();
        var row = table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, 1, 0, 0, 0), new(RowSourceTable.Joints, 1, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Relax);
        var block = table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, 9, 0, 0),
            new(RowSourceTable.ContactPairs, 0, 9, 0, 0), RowSoftness.Rigid, RowBoundKind.Coulomb, RowPasses.Relax);
        table.PatchNormal[block] = Vector3.UnitY;
        return (table, row, block);
    }

    /// <summary>Commits one substep of warm states: the block's first row impulse <paramref name="value"/>, and the row at its upper
    /// bound when <paramref name="value"/> exceeds 1 N·s, at its lower bound otherwise.</summary>
    private static void Substep(RowWarmStore store, RowTable table, int row, int block, float value)
    {
        store.CommitRow(table, row, true, value > 1f ? BoxSide.Upper : BoxSide.Lower);
        store.CommitBlock(table, block, [value, 0f, 0f], 10f);
        store.EndSubstep();
    }

    // A discarded candidate leaves no warm state, and a committed one keeps its own (failure excluded: a retried tick warm-started
    // from the discarded attempt, or a committed tick's warm states lost). Warm states 1 N·s (the row at its lower bound) kept; a
    // candidate commits 2 N·s (the row at its upper bound); discarded, the block reads 1 N·s and the row its lower bound; kept, 2 N·s
    // and its upper bound.
    [Theory]
    [InlineData(false, 1f)]
    [InlineData(true, 2f)]
    public void TheWarmStoreKeepsACommittedTickAndRollsBackADiscardedOne(bool commit, float expected)
    {
        var (table, row, block) = Rows();
        var store = new RowWarmStore();
        Substep(store, table, row, block, 1f);
        store.Keep();
        Substep(store, table, row, block, 2f);
        if (commit) store.Keep(); else store.Discard();
        Assert.True(store.TryRow(table, row, out var warm));
        Assert.Equal(expected > 1f ? BoxSide.Upper : BoxSide.Lower, warm.Side);
        var entry = store.MatchBlock(table, block);
        Assert.True(entry >= 0);
        Assert.Equal(expected, store.BlockImpulse(entry, 0));
    }

    // Reset forgets the kept warm states too (failure excluded: a Reset world warm-started from before its Reset). Warm states kept,
    // then Clear and Discard: no row or block is found.
    [Fact]
    public void ResetForgetsTheKeptWarmStates()
    {
        var (table, row, block) = Rows();
        var store = new RowWarmStore();
        Substep(store, table, row, block, 1f);
        store.Keep();
        store.Clear();
        store.Discard();
        Assert.False(store.TryRow(table, row, out _));
        Assert.Equal(-1, store.MatchBlock(table, block));
    }

    // A discarded candidate leaves no capture reaction (failure excluded: a retried tick's nozzle and rotor pushed by the discarded
    // attempt's blade impulse). A capture's blade impulse 1 N·s kept; a candidate records 2 N·s; discarded it reads 1, kept 2; after
    // Reset, 0.
    [Theory]
    [InlineData(false, 1f)]
    [InlineData(true, 2f)]
    public void CaptureReactionsKeepACommittedTickAndRollBackADiscardedOne(bool commit, float expected)
    {
        const uint declaration = 3;
        var table = new RowTable();
        var source = ((ulong)RowSourceStep.Airflow << 32) | declaration;
        var r = table.Add(new(RowFamily.DeclaredRow, RowSourceTable.RowSources, source, 0, 0, 0),
            new(RowSourceTable.RowSources, source, 0, 0, 0), RowSoftness.Declared, RowBoundKind.BudgetResolved, RowPasses.Relax);
        var reactions = new CaptureReactions();
        void Record(float blade)
        {
            reactions.Emit(declaration, 1f, 1f, []);
            var impulses = new float[table.Count];
            impulses[r] = blade;
            reactions.Commit(table, impulses, new float[table.Count]);
        }
        Record(1f);
        reactions.Keep();
        Record(2f);
        if (commit) reactions.Keep(); else reactions.Discard();
        Assert.Equal(expected, reactions.BladeImpulse(declaration));
        reactions.Clear();
        reactions.Discard();
        Assert.Equal(0f, reactions.BladeImpulse(declaration));
    }

    // A discarded candidate leaves no chamber departure, and restores one it ended (failure excluded: a retried release refused as
    // Busy by the discarded attempt's departure, or a departure the discarded attempt ended staying ended). Region 0 departing, kept;
    // the candidate ends it (payload removed) and starts region 1's. Discarded: region 0 departing, region 1 not; kept: the reverse.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChamberDeparturesKeepACommittedTickAndRollBackADiscardedOne(bool commit)
    {
        var departures = new ChamberDepartures();
        departures.Begin(0, 5);
        departures.Keep();
        departures.Sample(0, present: false, centreInside: true, 0f, 0f, 1f / 480f);
        departures.Begin(1, 6);
        if (commit) departures.Keep(); else departures.Discard();
        Assert.Equal((!commit, commit), (departures.IsDeparting(0), departures.IsDeparting(1)));
        Assert.Equal(!commit, departures.IsPayload(5));
        departures.Clear();
        departures.Discard();
        Assert.Equal((false, false), (departures.IsDeparting(0), departures.IsDeparting(1)));
    }
}
