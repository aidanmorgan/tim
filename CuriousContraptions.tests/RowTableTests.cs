using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The row table that lasts (Physics Core §5.5), through the solver kernel's test interface: rows are emitted again every
/// substep and keep their slots, those not emitted leave, and the order stays the canonical row order (Physics Core §8). What the
/// rows do to bodies over a Run is read in Runs.</summary>
public sealed class RowTableTests
{
    private const float Step = 1f / 480f;

    // T9. The canonical order is by bodies first, then by source; it decides the elimination, the sweep and the commit, which no Run
    // shows except through a tie. Each substep emits its rows (source, bodies) in its own order and expects the order worked out by hand.
    // Failure excluded: a merge that leaves a row in its old place, so that the result depends on which rows came first.
    [Fact]
    public void TheOrderIsCanonicalInEverySubstepWhateverWasEmittedBefore()
    {
        var table = new RowTable();
        // Two emission orders of the same rows.
        Assert.Equal([3, 4, 2, 1], Sources(table, (1, [2]), (2, [1, 2]), (3, [1]), (4, [1])));
        Assert.Equal([3, 4, 2, 1], Sources(table, (4, [1]), (1, [2]), (3, [1]), (2, [1, 2])));
        // A row acts on another body: it moves behind the others, then before them.
        Assert.Equal([3, 4, 1, 2], Sources(table, (1, [2]), (2, [3]), (3, [1]), (4, [1])));
        Assert.Equal([1, 3, 4, 2], Sources(table, (1, [1]), (2, [3]), (3, [1]), (4, [1])));
        // One row leaves as another joins; then only the row that left is there.
        Assert.Equal([1, 3, 5, 2], Sources(table, (5, [1]), (1, [1]), (2, [3]), (3, [1])));
        Assert.Equal([4], Sources(table, (4, [1])));
        Assert.Empty(Sources(table));
    }

    // T9. Rows added after the order was made (a release admitted to the assembled table) take their places in it, a row emitted in the
    // substep before among them. Failure excluded: a row that is solved out of place, or not at all, because it came late.
    [Fact]
    public void RowsAddedAfterTheOrderIsMadeTakeTheirPlaces()
    {
        var table = new RowTable();
        Assert.Equal([1, 2, 3], Sources(table, (1, [1]), (2, [1]), (3, [1])));
        Assert.Equal([1, 3], Sources(table, (3, [1]), (1, [1])));
        Add(table, 2, [1]);
        Add(table, 4, [1]);
        table.Sort();
        Assert.Equal([1, 2, 3, 4], Ordered(table));
    }

    // T9. One key names one row of a substep; a second row under it is refused by name. Control: the next substep may use the key again.
    // Failure excluded: two contacts or two joints that share one row, so one of them holds nothing.
    [Fact]
    public void AKeyAddedTwiceInOneSubstepIsRefusedWithTheKeyNamed()
    {
        var table = new RowTable();
        Add(table, 7, [1]);
        var refusal = Assert.Throws<InvalidOperationException>(() => Add(table, 7, [2]));
        Assert.Contains("Source = 7", refusal.Message);
        table.Clear();
        Add(table, 7, [2]);
        Assert.Equal(1, table.RowCount);
    }

    public enum OnceGiven { Restitution, Friction, PowerLimit }

    // T10. A value a row was given in one substep is gone when the next emits the row without it. A 1 kg body meets a floor at 1 m/s or a
    // drive toward 2 m/s. Bounce: restitution 0.5 sends it back at 0.5 m/s, none leaves it still. Friction: coefficient 0.5 of a normal
    // impulse of 1 N·s takes 0.5 m/s of its 1 m/s sideways, none takes nothing. Power: 1 W for one substep gives the drive
    // 1/480/2 N·s, about 1 mm/s; without the limit it reaches 2 m/s. Each value is worked out from the law, and the tolerance, 1 cm/s,
    // is far below the difference between the two. Failure excluded: a floor that still bounces, or a drive that stays weak, after the
    // part that said so has changed.
    [Theory]
    [InlineData(OnceGiven.Restitution, .5f, 0f)]
    [InlineData(OnceGiven.Friction, .5f, 1f)]
    [InlineData(OnceGiven.PowerLimit, 0f, 2f)]
    public void AValueGivenInOneSubstepIsGoneInTheNext(OnceGiven value, float given, float without)
    {
        var table = new RowTable();
        Assert.Equal(given, Solve(table, value, true), .01f);
        Assert.Equal(without, Solve(table, value, false), .01f);
    }

    /// <summary>One substep on <paramref name="table"/>, its rows emitted with or without the value: the body's speed along the case's
    /// axis at its end, y for a bounce, x for friction and for the drive.</summary>
    private static float Solve(RowTable table, OnceGiven value, bool given)
    {
        var bodies = new RowBodyTable();
        var start = value == OnceGiven.PowerLimit ? Vector3.Zero : new Vector3(1f, -1f, 0f);
        bodies.Add(1, 1f, Quaternion.Identity, new(6f), start, Vector3.Zero, start, Vector3.Zero);
        var payers = new LedgerPayers();
        payers.AddStore(100f, 100f);
        table.Clear();
        const RowPasses all = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;
        if (value == OnceGiven.PowerLimit)
        {
            var drive = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, 1, 0, 0, 0), new(RowSourceTable.Drives, 1, 0, 0, 0),
                RowSoftness.Rigid, RowBoundKind.BudgetResolved, all);
            table.AddEntry(1, Vector3.UnitX, Vector3.Zero);
            table.TargetPush[drive] = table.TargetRelax[drive] = table.TargetPostBounce[drive] = table.TargetKick[drive] = 2f;
            table.EffortLimit[drive] = 10f;
            table.StorePayer[drive] = 0;
            if (given) table.PowerLimit[drive] = 1f;
        }
        else
        {
            var normal = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 1, 0, 0),
                new(RowSourceTable.ContactPairs, 0, 1, 0, 0), RowSoftness.Rigid, RowBoundKind.Fixed, all);
            table.AddEntry(1, Vector3.UnitY, Vector3.Zero);
            table.Lower[normal] = 0f; table.Approach[normal] = 1f; table.BounceThreshold[normal] = .1f;
            if (given && value == OnceGiven.Restitution) table.Restitution[normal] = .5f;
            var slip = table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, 1, 0, 0),
                new(RowSourceTable.ContactPairs, 0, 1, 0, 0), RowSoftness.Rigid, RowBoundKind.Coulomb,
                RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            table.AddEntry(1, Vector3.UnitX, Vector3.Zero);
            table.CoulombBlock[slip] = 0; table.PatchNormal[slip] = Vector3.UnitY; table.Direction[slip] = Vector3.UnitX;
            table.AddNormalRow(normal, 1f);
            if (given && value == OnceGiven.Friction) table.Coefficient[slip] = .5f;
        }
        table.Sort();
        new BudgetResolver().Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        return value == OnceGiven.Restitution ? bodies.Velocity[0].Y : bodies.Velocity[0].X;
    }

    // T12. A row may act on any number of bodies. One on nine joins two rows that keep their slots: it stands where the canonical order
    // puts it, and the others keep their slots, bodies and warm values. Control: the same table without that row, before and after. Failure excluded:
    // a Run stopped, or another row's bodies overwritten, by a row with more bodies than the table had places for.
    [Fact]
    public void ARowOnNineBodiesStandsInOrderAndLeavesTheOthersAsTheyWere()
    {
        var table = new RowTable();
        uint[] nine = [9, 8, 7, 6, 5, 4, 3, 2, 1];
        (ulong, uint[])[] others = [(1, [2, 1]), (2, [3])];
        Assert.Equal([1, 2], Sources(table, others));
        var slots = table.Rows.ToArray();
        RowWarm lower = new(true, true, BoxSide.Lower, new(1f, 0f, 0f), 0f, default, 0), upper = lower with { Side = BoxSide.Upper };
        (table.Warm[slots[0]], table.Warm[slots[1]]) = (lower, upper);
        Assert.Equal([1, 3, 2], Sources(table, [.. others, (3, nine)]));
        Assert.Equal([lower, upper], new[] { table.Warm[slots[0]], table.Warm[slots[1]] });
        Assert.Equal(slots, table.Rows[..2].ToArray());
        Assert.Equal([1u, 2u], table.CoSolveKey(slots[0]).ToArray());
        Assert.Equal([3u], table.CoSolveKey(slots[1]).ToArray());
        Assert.Equal(nine.Order(), table.CoSolveKey(table.Rows[2]).ToArray());
        Assert.Equal([1, 2], Sources(table, others));
        Assert.Equal(slots, table.Rows.ToArray());
    }

    // The islands of a lasting table are kept while nothing changes and found again when a row or a body does. Two bodies on one row are
    // one island; when that row lets go of one, it is another's or its own. Failure excluded: parts solved together after they came
    // apart, or a part whose contact is solved in no island.
    [Fact]
    public void TheIslandsFollowTheRowsAndTheBodies()
    {
        var table = new RowTable();
        var partition = new IslandPartition();
        var bodies = new RowBodyTable();
        AddBodies(bodies, 1, 2, 3);
        Assert.Equal([[1, 2], [3]], Islands((1, [1, 2]), (2, [3])));
        Assert.Equal([[1, 2], [3]], Islands((1, [1, 2]), (2, [3])));
        Assert.Equal([[1], [2, 3]], Islands((1, [1]), (2, [2, 3])));
        Assert.Equal([[1]], Islands((1, [1])));
        // The same row over other bodies: body 1 now stands behind a new body 0.
        bodies.Clear();
        AddBodies(bodies, 0, 1);
        Assert.Equal([[1]], Islands((1, [1])));

        uint[][] Islands(params (ulong Source, uint[] Bodies)[] rows)
        {
            Sources(table, rows);
            partition.Partition(table, bodies, Step);
            return [.. Enumerable.Range(0, partition.IslandCount).Select(island =>
                partition.IslandBodies(island).ToArray().Select(body => bodies.Handle[body]).ToArray())];
        }
    }

    // The body table's lookup. Failure excluded: a row's impulse moves the body that had the place in an earlier substep, or a part that
    // cannot move at all.
    [Fact]
    public void ABodyIsFoundWhereItStandsNowAndAnAbsentOneNowhere()
    {
        var bodies = new RowBodyTable();
        AddBodies(bodies, 2, 5, 9);
        Assert.Equal([0, 1, 2], new[] { bodies.IndexOf(2), bodies.IndexOf(5), bodies.IndexOf(9) });
        bodies.Clear();
        AddBodies(bodies, 5, 7);
        Assert.Equal([0, 1], new[] { bodies.IndexOf(5), bodies.IndexOf(7) });
        foreach (var absent in new uint[] { 0, 2, 6, 9, 10, uint.MaxValue }) Assert.Equal(-1, bodies.IndexOf(absent));
    }

    private static void AddBodies(RowBodyTable bodies, params uint[] handles)
    {
        foreach (var handle in handles)
            bodies.Add(handle, 1f, Quaternion.Identity, new(6f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
    }

    /// <summary>Emits <paramref name="rows"/> in one substep and returns their sources in the table's order.</summary>
    private static ulong[] Sources(RowTable table, params (ulong Source, uint[] Bodies)[] rows)
    {
        table.Clear();
        foreach (var (source, bodies) in rows) Add(table, source, bodies);
        table.Sort();
        return Ordered(table);
    }

    private static ulong[] Ordered(RowTable table) => [.. table.Order.Take(table.RowCount).Select(r => table.Key[r].Source)];

    private static void Add(RowTable table, ulong source, uint[] bodies)
    {
        table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, source, 0, 0, 0), new(RowSourceTable.Joints, source, 0, 0, 0),
            RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Relax);
        foreach (var body in bodies) table.AddEntry(body, Vector3.UnitY, Vector3.Zero);
    }
}
