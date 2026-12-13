using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The airflow L2S step's laws (Multi-Domain §4, Airflow source and rotary capture, one mechanism) through the L8 charge and
/// solver kernel test interfaces on built values: a source's allocation by the receiver rule within its limit, the reservation of its
/// allocations to receivers other than captures on its payer, and each capture's row-source record through L4's intake. The step over
/// the delivered gather runs in <c>RotaryAirflowRuntimeTests</c> and <c>AirflowSupplyIntegrationTests</c>; the shaft-paid limit is
/// <c>ShaftPaidJetAllowanceTests</c>'.</summary>
public sealed class AirflowStepTests
{
    private const float Step = 1f / 480f;

    // A source's branches take their whole requests when they fit its limit and share it in proportion to request when they do not
    // (failure excluded: a source paying more than its limit, or a near receiver starving a far one out of order). Requests 2 and
    // 1 N·s: within a 6 N·s limit, 2 and 1; within 1.5 N·s, 1 and 0.5.
    [Theory]
    [InlineData(6f, 2f, 1f)]
    [InlineData(1.5f, 1f, .5f)]
    public void BranchesShareTheirSourcesLimitInProportionToRequest(float limit, float first, float second)
    {
        float[] requests = [2f, 1f];
        AirflowStep.Allocate(requests, limit);
        Assert.Equal((first, second), (requests[0], requests[1]));
    }

    // The transfer clamps (Multi-Domain §4, Clamps: 64 m/s² and 1024 rad/s², proportional scaling) scale a body's substep airflow
    // impulses so its velocity and spin changes stay within them (failure excluded: a light payload flung far past the stated clamp, or
    // a body within it slowed). Per 1/480 s substep the bounds are 0.1333 m/s and 2.133 rad/s: a change at the bound keeps scale 1 (the
    // boundary); twice the linear bound gives 0.5; four times the angular bound with the linear at its bound gives 0.25 (the stricter).
    [Theory]
    [InlineData(64f / 480f, 0f, 1f)]
    [InlineData(2f * 64f / 480f, 0f, .5f)]
    [InlineData(64f / 480f, 4f * 1024f / 480f, .25f)]
    public void TheTransferClampsScaleABodysAirflowImpulsesProportionally(float velocityChange, float spinChange, float scale) =>
        Assert.Equal(scale, AirflowStep.TransferScale(new(velocityChange, 0f, 0f), new(0f, 0f, spinChange), Step), 1e-6f);

    // A source's payer reserves the energy its allocations to other receivers carry before its captures are resolved, and none for its
    // captures' own allocations (failure excluded: a capture's excess spending what a ball's jet already holds, or a capture's own
    // allocation reserved twice). Allocations of 1 N·s to a ball and 0.5 N·s to a capture's branch at 12 m/s: 12 J reserved, not 18.
    [Fact]
    public void ThePayerReservesOnlyItsOtherReceiversAllocations()
    {
        var payers = new LedgerPayers();
        var payer = payers.AddStore(100f, 100f);
        Assert.Equal(12f, AirflowStep.ReserveOtherReceivers(payers, payer, [1f, .5f], [false, true], 12f));
        Assert.Equal(12f, payers.Reserved[payer]);
    }

    // A capture's consumer set is its driving sources, each with the energy its allocation carries (failure excluded: a capture paid by
    // a source whose jet resists it, by a source that gave it nothing, or at the wrong energy). Source 0 (payer 3, 12 m/s) gives two
    // branches 0.25 N·s each with loads +1 and +1 N; source 1 (payer 4, 6 m/s) gives 0.25 N·s with load −1 N; source 2 (payer 5)
    // gives 0.5 N·s with load 0. Toward Ω > 0: one consumer, payer 3 with 0.5 × 12 = 6 J. Reversed (Ω < 0): payer 4 with 1.5 J.
    // Below cut-in (Ω = 0): none. Each consumer's source slot is listed in the consumers' order (the reaction pair charges it).
    [Theory]
    [InlineData(4f, 3, 6f, 0)]
    [InlineData(-4f, 4, 1.5f, 1)]
    [InlineData(0f, -1, 0f, -1)]
    public void ACapturesConsumersAreItsDrivingSourcesWithTheirAllocationsEnergy(float target, int payer, float energy, int source)
    {
        var column = new List<LedgerConsumer> { new(9, 1f) };
        var sources = new List<int>();
        var (start, count) = AirflowStep.CaptureConsumers(
            [new(0, 3, 12f, .25f, 1f), new(1, 4, 6f, .25f, -1f), new(0, 3, 12f, .25f, 1f), new(2, 5, 12f, .5f, 0f)], target, column, sources);
        Assert.Equal(1, start);
        if (payer < 0) { Assert.Equal(0, count); Assert.Empty(sources); return; }
        Assert.Equal(1, count);
        Assert.Equal(payer, column[start].Payer);
        Assert.Equal(energy, column[start].Energy, energy * 1e-6f);
        Assert.Equal([source], sources);
    }

    // At or above cut-in a capture's record is the damper toward Ω, bounded on Ω's side at its standstill impulse and paid by its
    // consumer set; below cut-in it is the passive damper with no bound and no payer (failure excluded: a capture driving without a
    // payer, a bound on the resisting side, or a passive rotor driven). Response b = 0.25 N·m·s/rad toward ±4 rad/s with two
    // consumers; and the passive b = 2 N·m·s/rad: through L4's intake the row is Declared(0, b, Ω), bounded at b·4·h on Ω's side only,
    // with both consumers; the passive row is Declared(0, 2, 0), unbounded, with none.
    [Theory]
    [InlineData(4f)]
    [InlineData(-4f)]
    [InlineData(0f)]
    public void ACapturesRecordIsTheBoundedDamperAboveCutInAndThePassiveDamperBelow(float target)
    {
        var response = target == 0f ? new RotaryAirflowResponse(0f, 2f, 0f) : new RotaryAirflowResponse(.5f, .25f, target);
        var record = AirflowStep.CaptureRecord(9, 1, 2, Vector3.UnitZ, response, Step, 0, target == 0f ? 0 : 2);
        var table = new RowTable();
        // The rotor (handle 1) is the substep's one dynamic body; the static hinge base (handle 2) gets no entry.
        var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, new(1f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        RowSourceAssembly.Add(table, bodies, record, [new(0, .75f), new(1, .25f)], Step);
        Assert.Equal(1, table.Count);
        Assert.Equal((response.Resistance, target, 1), (table.Damping[0], table.TargetRelax[0], table.EntryCount[0]));
        if (target == 0f)
        {
            Assert.Equal((RowBoundKind.Fixed, float.NegativeInfinity, float.PositiveInfinity, 0),
                (table.Bound[0], table.Lower[0], table.Upper[0], table.ConsumerCount[0]));
            return;
        }
        var effort = .25f * 4f * Step;
        Assert.Equal((RowBoundKind.BudgetResolved, 2, effort), (table.Bound[0], table.ConsumerCount[0], table.EffortLimit[0]));
        Assert.Equal(target > 0f ? (float.NegativeInfinity, effort) : (-effort, float.PositiveInfinity), (table.Lower[0], table.Upper[0]));
    }
}
