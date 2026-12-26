using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The generic L2S <c>RowSource</c> intake (Physics Core §5.5, §8 canonical row order; story ENGINE-ROW-KERNEL, row-source
/// intake and warm key, planning input (9)) through the solver kernel test interface on built tables: L2S records, the row-source
/// override (a test builder, <see cref="RowSourceOverride"/>), L4's <see cref="RowSourceAssembly"/> and S's passes. No delivered source
/// stops emitting while declared, so no Run reaches a withheld record; the built tables are the case's only form. A record with no
/// stiffness or damping is read in a Run of a rotary capture.</summary>
public sealed class RowSourceIntakeTests
{
    private const float Step = 1f / 480f;
    private const int TicksPerSecond = 120;
    private const uint Rotor = 1, Lower = 3, Upper = 5;

    /// <summary>A capture-shaped record on the free rotor's z axis: <c>Declared(0, c, Ω)</c>, `BudgetResolved` one-sided on Ω's side at
    /// its standstill impulse c·|Ω|·h.</summary>
    private static RowSourceRecord Capture(uint declaration, float damping, float target) =>
        new(RowSourceStep.Airflow, declaration, 0, 1, Rotor, Vector3.Zero, Vector3.UnitZ, 0, Vector3.Zero, Vector3.Zero, 0f, 0f, damping,
            target, RowBoundKind.BudgetResolved, 0f, 0f, damping * MathF.Abs(target) * Step, target > 0f ? BoxSide.Upper : BoxSide.Lower);

    // A BudgetResolved record names the side its bound acts on; one naming no side (BoxSide.Free) is refused at intake, before its
    // hk + c is read, so a zero-damping record cannot hide it (failure excluded: a budgeted row admitted with no bound on either side,
    // a capture paying nothing for any torque). Control: the same record bounded on its Upper side adds one row, bounded above at its
    // effort limit and open below. Owner-delegated exception (coordinator, 19 December 2026): no Run produces a record with no bound
    // side. Its only producer, AirflowStep.CaptureRecord (AirflowStep.cs:107-117), makes a BudgetResolved record only when Ω ≠ 0 and
    // names Upper or Lower from Ω's sign, and Ω is clamped to at least the smallest positive f32 (RotaryAirflowLaw.cs:54); run log E6.
    [Theory]
    [InlineData(true, .2f)]
    [InlineData(true, 0f)]
    [InlineData(false, .2f)]
    public void ABudgetResolvedRecordWithNoBoundSideIsRefused(bool free, float damping)
    {
        var record = Capture(Lower, damping, 4f) with { BoundSide = free ? BoxSide.Free : BoxSide.Upper };
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(Rotor, 1f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        if (free)
        {
            Assert.Throws<ArgumentException>(() => RowSourceAssembly.Add(table, bodies, record, [], Step));
            return;
        }
        RowSourceAssembly.Add(table, bodies, record, [], Step);
        Assert.Equal(1, table.RowCount);
        Assert.Equal((float.NegativeInfinity, record.EffortLimit), (table.Lower[0], table.Upper[0]));
    }

    // The warm key of a row source is its emitting declaration and row index, never its record's slot (failure excluded: a row
    // warm-started by its slot in the RowSources table, which hands the remaining row the withheld row's bound side, or a stale warm
    // state starting a re-emitted row after a gap). Zero gravity; a free rotor of 0.1 kg·m² from rest; the override sets two records in every
    // substep: Declared(0, 0.2 N·m·s, +4 rad/s) bounded above at 1.67 mN·m·s (the lower handle) and Declared(0, 0.1 N·m·s, −4 rad/s)
    // bounded below at −0.83 mN·m·s, so their impulses keep opposite signs, and withholds the lower-handle record at substep 10 only.
    // A Declared row is an exact compliant row (Solver Annex, coordinator ruling B), so its warm state is its activity and bound side,
    // never an impulse. At substep 10 the remaining row's warm state is its own committed side of substep 9; at 11 its own side of 10,
    // while the withheld row, emitted again, has none.
    [Fact]
    public void ARowSourcesWarmStateFollowsItsDeclarationNotItsRecordSlot()
    {
        const int withheld = 10;
        var intake = new RowSourceOverride();
        intake.Set(Capture(Lower, .2f, 4f));
        intake.Set(Capture(Upper, .1f, -4f));
        intake.Withhold(RowSourceStep.Airflow, Lower, withheld);
        var passes = new SubstepPasses();
        var table = new RowTable(); var bodies = new RowBodyTable();
        var spin = Vector3.Zero;
        var committed = new Dictionary<uint, BoxSide>();
        for (var substep = 0; substep <= withheld + 1; substep++)
        {
            var records = new List<RowSourceRecord>();
            var consumers = new List<LedgerConsumer>();
            intake.Apply(substep, records, consumers);
            table.Clear(); bodies.Clear();
            bodies.Add(Rotor, 1f, Quaternion.Identity, new(10f), Vector3.Zero, spin, Vector3.Zero, spin);
            foreach (var record in records) RowSourceAssembly.Add(table, bodies, record, consumers.ToArray(), Step);
            table.Sort();
            var rows = table.Rows.ToArray().ToDictionary(r => (uint)table.WarmKey[r].Source, r => r);
            if (substep == withheld)
            {
                Assert.False(rows.ContainsKey(Lower));
                Assert.Equal(BoxSide.Lower, committed[Upper]);
                Assert.True(passes.Warm.TryRow(table, rows[Upper], out var warm));
                Assert.Equal(committed[Upper], warm.Side);
            }
            if (substep == withheld + 1)
            {
                Assert.False(passes.Warm.TryRow(table, rows[Lower], out _));
                Assert.True(passes.Warm.TryRow(table, rows[Upper], out var warm));
                Assert.Equal(committed[Upper], warm.Side);
            }
            var diagnostics = new SolverDiagnostics();
            diagnostics.BeginTick(); diagnostics.BeginSubstep();
            passes.Push(table, bodies, Step, diagnostics);
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
            spin = bodies.Spin[0];
            committed.Clear();
            foreach (var (declaration, r) in rows)
            {
                committed[declaration] = passes.Status[r] switch
                {
                    RowStatus.AtUpperBound => BoxSide.Upper, RowStatus.AtLowerBound => BoxSide.Lower, _ => BoxSide.Free,
                };
                Assert.True(declaration == Lower ? passes.Impulse[r] >= 0f : passes.Impulse[r] <= 0f,
                    $"declaration {declaration} at substep {substep}: λ {passes.Impulse[r]}");
            }
        }
    }

    // A row source with hk + c = 0 declares no row (Physics Core §5.5 Declared; failure excluded: a zero damper emitted as a rigid row
    // that locks its coordinate). A rotor (axial inertia 0.1 kg·m²) spinning at 5 rad/s on a frictionless continuous hinge under a
    // rotary capture with no airflow, so below cut-in its record is the passive damper Declared(0, b, 0), b = p_max ÷ g (Multi-Domain
    // §4). With p_max 10⁻³⁷ m/rad and g 10³⁷ the quotient underflows to b = 0, an hk + c = 0 record: after 1 s the rotor still turns at
    // 5 rad/s within 1 % (a rigid row stops it). Control: p_max 0.5 m/rad and g 2 give b = 0.25 N·m·s, which slows it at b/I = 2.5 s⁻¹ to
    // about 0.41 rad/s, under 1 rad/s (a capture adding no row leaves 5 rad/s). Probed: 5.00000 and 0.41310 rad/s.
    [Theory]
    [InlineData(1e-37f, 1e37f, false)]
    [InlineData(.5f, 2f, true)]
    public void ARotaryCaptureWithNoDampingAddsNoRowAndLeavesItsRotorTurning(float maximumPitch, float response, bool damped)
    {
        const float spin = 5f;
        var scene = new LawScene(false);
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var support = scene.StaticBox(new(2, 5, 0), new(.05f));
        var rotor = scene.Sphere(new(2, 5, 0), .05f, 10, LawMaterial.Domino, default, new(spin, 0, 0), 0, 0);
        scene.DeclareMassFrame(rotor, new(.1f));
        scene.Own(rotor, support);
        var hinge = scene.Revolute(support, rotor, new(Vector3.Zero, alongX), new(Vector3.Zero, alongX), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, hinge, response, maximumPitch, 1f, 10f, null,
            [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var turning = scene.Admit().Step(TicksPerSecond)[rotor].Angular.X;
        if (damped) Assert.True(turning < 1f, $"the damped rotor still turns at {turning:F4} rad/s after 1 s");
        else Assert.True(MathF.Abs(turning - spin) <= .01f * spin, $"the undamped rotor turns at {turning:F4} rad/s after 1 s");
    }
}
